using System.Diagnostics;

using Frosty.Data.Ebx;
using Frosty.Data.Interfaces;
using Frosty.Data.IO.Ebx;
using Frosty.Data.IO;
using Frosty.Data.Managers.Entries;
using Frosty.Data.Managers.Infos;
using Frosty.Data.Managers.Loaders;
using Frosty.Data.Managers.Patch;
using Frosty.Data.Resources;
using Frosty.Data.TypeSdk;
using Frosty.Data.Utils;
using Frosty.Toolkit.IO;

using Microsoft.Extensions.Logging;

namespace Frosty.Data.Managers;

/// <summary>
/// Manages everything related to Assets from the game.
/// </summary>
public static class AssetManager
{
    public static bool IsInitialized { get; private set; }

    private static readonly Dictionary<int, BundleInfo> s_bundleMapping = new();

    private static readonly Dictionary<string, EbxAssetEntry> s_ebxNameMapping = new();
    private static readonly Dictionary<Guid, EbxAssetEntry> s_ebxGuidMapping = new();

    private static readonly Dictionary<string, ResAssetEntry> s_resNameMapping = new();
    private static readonly Dictionary<ulong, ResAssetEntry> s_resRidMapping = new();

    private static readonly Dictionary<Guid, ChunkAssetEntry> s_chunkGuidMapping = new();

    /// <summary>
    /// Cache Versions:
    /// <para>1 - Initial Version</para>
    /// <para>2 - Nothing changed in the format just bumped up that the cache gets regenerated, bc bundled chunks did not always had their logical offset/size stored</para>
    /// <para>3 - Completely changed what needs to be stored</para>
    /// </summary>
    private const uint c_cacheVersion = 3;
    private const ulong c_cacheMagic = 0x02005954534F5246;

    /// <summary>
    /// Parses the games SuperBundles and creates lookups for all Assets, Bundles and SuperBundles.
    /// </summary>
    /// <param name="patchResult">The <see cref="PatchResult"/> that all the changes will get added to, if it is not null and a previous cache exists.</param>
    /// <returns>False if the initialization failed.</returns>
    public static bool Initialize(PatchResult? patchResult = null)
    {
        if (IsInitialized)
        {
            return true;
        }

        if (!FileSystemManager.IsInitialized)
        {
            FrostyLogger.Logger.LogError("FileSystemManager isn’t initialized.");
            return false;
        }

        if (!ResourceManager.IsInitialized)
        {
            FrostyLogger.Logger.LogError("ResourceManager isn’t initialized.");
            return false;
        }

        if (!ReadCache(out List<EbxAssetEntry> prePatchEbx, out List<ResAssetEntry> prePatchRes,
                out List<ChunkAssetEntry> prePatchChunks))
        {
            Stopwatch timer = new();

            if (FileSystemManager.BundleFormat == BundleFormat.Dynamic2018 || FileSystemManager.BundleFormat == BundleFormat.SuperBundleManifest)
            {
                FrostyLogger.Logger.LogInformation("Loading FileInfos from catalogs");

                timer.Start();
                ResourceManager.LoadInstallChunks();
                timer.Stop();

                FrostyLogger.Logger.LogInformation($"Loaded FileInfos from catalogs in {timer.Elapsed.TotalSeconds} seconds");
            }

            IAssetLoader assetLoader = GetAssetLoader();

            FrostyLogger.Logger.LogInformation("Loading Assets from SuperBundles");

            timer.Restart();
            assetLoader.Load();
            timer.Stop();

            FrostyLogger.Logger.LogInformation($"Loaded Assets from SuperBundles in {timer.Elapsed.TotalSeconds} seconds");

            ResourceManager.CLearInstallChunks();

            FrostyLogger.Logger.LogInformation("Indexing EBX");

            timer.Restart();
            DoEbxIndexing();
            timer.Stop();

            FrostyLogger.Logger.LogInformation($"Indexed EBX in {timer.Elapsed.TotalSeconds} seconds");

            WriteCache();

            if (prePatchEbx.Count > 0 || prePatchRes.Count > 0 || prePatchChunks.Count > 0)
            {
                if (patchResult != null)
                {
                    // modified/added ebx
                    foreach (EbxAssetEntry ebxAssetEntry in s_ebxNameMapping.Values)
                    {
                        EbxAssetEntry? prePatch = prePatchEbx.Find(e =>
                            e.Name.Equals(ebxAssetEntry.Name, StringComparison.OrdinalIgnoreCase));
                        if (prePatch is not null)
                        {
                            if (prePatch.Sha1 != ebxAssetEntry.Sha1)
                            {
                                patchResult.Modified.Ebx.Add(ebxAssetEntry.Name);
                                prePatchEbx.Remove(prePatch);
                            }
                        }
                        else
                        {
                            patchResult.Added.Ebx.Add(ebxAssetEntry.Name);
                        }
                    }

                    // modified/added res
                    foreach (ResAssetEntry resAssetEntry in s_resNameMapping.Values)
                    {
                        ResAssetEntry? prePatch = prePatchRes.Find(e =>
                            e.Name.Equals(resAssetEntry.Name, StringComparison.OrdinalIgnoreCase));
                        if (prePatch is not null)
                        {
                            if (prePatch.Sha1 != resAssetEntry.Sha1)
                            {
                                patchResult.Modified.Res.Add(resAssetEntry.Name);
                                prePatchRes.Remove(prePatch);
                            }
                        }
                        else
                        {
                            patchResult.Added.Res.Add(resAssetEntry.Name);
                        }
                    }

                    // modified/added chunks
                    foreach (ChunkAssetEntry chunkAssetEntry in s_chunkGuidMapping.Values)
                    {
                        ChunkAssetEntry? prePatch = prePatchChunks.Find(e =>
                            e.Id.Equals(chunkAssetEntry.Id));
                        if (prePatch is not null)
                        {
                            if (prePatch.Sha1 != chunkAssetEntry.Sha1)
                            {
                                patchResult.Modified.Chunks.Add(chunkAssetEntry.Id);
                                prePatchChunks.Remove(prePatch);
                            }
                        }
                        else
                        {
                            patchResult.Added.Chunks.Add(chunkAssetEntry.Id);
                        }
                    }

                    // removed ebx
                    foreach (EbxAssetEntry ebxAssetEntry in prePatchEbx)
                    {
                        patchResult.Removed.Ebx.Add(ebxAssetEntry.Name);
                    }

                    // removed res
                    foreach (ResAssetEntry resAssetEntry in prePatchRes)
                    {
                        patchResult.Removed.Res.Add(resAssetEntry.Name);
                    }

                    // removed chunks
                    foreach (ChunkAssetEntry chunkAssetEntry in prePatchChunks)
                    {
                        patchResult.Removed.Chunks.Add(chunkAssetEntry.Id);
                    }
                }

                prePatchEbx.Clear();
                prePatchRes.Clear();
                prePatchChunks.Clear();
            }
        }

        FrostyLogger.Logger.LogInformation("Initializing finished");

        IsInitialized = true;
        return true;
    }

    #region -- GetEntry --

    #region -- Bundle --

    /// <summary>
    /// Gets the <see cref="BundleInfo"/> by hash.
    /// </summary>
    /// <param name="inHash">The hash of the Bundle.</param>
    /// <returns>The <see cref="BundleInfo"/> or null if it doesn't exist.</returns>
    public static BundleInfo? GetBundleInfo(int inHash)
    {
        return s_bundleMapping.GetValueOrDefault(inHash);
    }

    #endregion

    #region -- AssetEntry --

    #region -- Ebx --

    /// <summary>
    /// Gets the <see cref="EbxAssetEntry"/> by name.
    /// </summary>
    /// <param name="name">The name of the Ebx.</param>
    /// <returns>The <see cref="EbxAssetEntry"/> or null if it doesn't exist.</returns>
    public static EbxAssetEntry? GetEbxAssetEntry(string name)
    {
        return s_ebxNameMapping.GetValueOrDefault(name.ToLower());
    }

    /// <summary>
    /// Gets the <see cref="EbxAssetEntry"/> by <see cref="Guid"/>.
    /// </summary>
    /// <param name="guid">The <see cref="Guid"/> of the Ebx.</param>
    /// <returns>The <see cref="EbxAssetEntry"/> or null if it doesn't exist.</returns>
    public static EbxAssetEntry? GetEbxAssetEntry(Guid guid)
    {
        return s_ebxGuidMapping.GetValueOrDefault(guid);
    }

    #endregion

    #region -- Res --

    /// <summary>
    /// Gets the <see cref="ResAssetEntry"/> by name.
    /// </summary>
    /// <param name="name">The name of the Res.</param>
    /// <returns>The <see cref="ResAssetEntry"/> or null if it doesn't exist.</returns>
    public static ResAssetEntry? GetResAssetEntry(string name)
    {
        return s_resNameMapping.GetValueOrDefault(name.ToLower());
    }

    /// <summary>
    /// Gets the <see cref="ResAssetEntry"/> by Rid.
    /// </summary>
    /// <param name="resRid">The Rid of the Res.</param>
    /// <returns>The <see cref="ResAssetEntry"/> or null if it doesn't exist.</returns>
    public static ResAssetEntry? GetResAssetEntry(ulong resRid)
    {
        return s_resRidMapping.GetValueOrDefault(resRid);
    }

    #endregion

    #region -- Chunk --

    /// <summary>
    /// Gets the <see cref="ChunkAssetEntry"/> by Id.
    /// </summary>
    /// <param name="chunkId">The Id of the Res.</param>
    /// <returns>The <see cref="ChunkAssetEntry"/> or null if it doesn't exist.</returns>
    public static ChunkAssetEntry? GetChunkAssetEntry(Guid chunkId)
    {
        return s_chunkGuidMapping.GetValueOrDefault(chunkId);
    }

    #endregion

    #endregion

    #endregion

    #region -- GetAsset --

    public static EbxPartition GetEbxPartition(EbxAssetEntry entry)
    {
        using (BlockAccessor accessor = new(GetAsset(entry)))
        {
            return EbxPartition.Deserialize(accessor);
        }
    }

    public static T GetResAs<T>(ResAssetEntry entry)
        where T : Resource, new()
    {
        using (BlockAccessor accessor = new(GetAsset(entry)))
        {
            T retVal = new();
            retVal.Deserialize(accessor, entry.ResMeta);

            return retVal;
        }
    }

    public static Block<byte> GetAsset(AssetEntry entry)
    {
        return entry.FileInfo!.GetData((int)entry.OriginalSize);
    }

    public static Block<byte> GetRawAsset(AssetEntry entry)
    {
        return entry.FileInfo!.GetRawData();
    }

    #endregion

    public static IEnumerable<string> GetEbxNames() => s_ebxNameMapping.Keys;
    public static IEnumerable<string> GetResNames() => s_resNameMapping.Keys;
    public static IEnumerable<Guid> GetChunkIds() => s_chunkGuidMapping.Keys;

    public static IEnumerable<BundleInfo> EnumerateBundleInfos()
    {
        foreach (BundleInfo bundle in s_bundleMapping.Values)
        {
            yield return bundle;
        }
    }

    public static IEnumerable<EbxAssetEntry> EnumerateEbxAssetEntries()
    {
        foreach (EbxAssetEntry entry in s_ebxNameMapping.Values)
        {
            yield return entry;
        }
    }

    public static IEnumerable<ResAssetEntry> EnumerateResAssetEntries()
    {
        foreach (ResAssetEntry entry in s_resNameMapping.Values)
        {
            yield return entry;
        }
    }

    public static IEnumerable<ChunkAssetEntry> EnumerateChunkAssetEntries()
    {
        foreach (ChunkAssetEntry entry in s_chunkGuidMapping.Values)
        {
            yield return entry;
        }
    }

    internal static BundleInfo AddBundle(string name, SuperBundleInstallChunk sbIc)
    {
        BundleInfo bundle = new(name, sbIc);
        bool success = s_bundleMapping.TryAdd(bundle.Id, bundle);
        Debug.Assert(success, "fuck");
        return bundle;
    }

    private static void UpdateBundle(string inName, BundleInfo inBundleInfo)
    {
        BundleInfo bundle = new(inName, inBundleInfo.Parent);
        s_bundleMapping.Remove(inBundleInfo.Id);
        bool success = s_bundleMapping.TryAdd(bundle.Id, bundle);
        Debug.Assert(success, "fuck");
    }

    private static IAssetLoader GetAssetLoader()
    {
        switch (FileSystemManager.BundleFormat)
        {
            case BundleFormat.Dynamic2018:
                return new Dynamic2018AssetLoader();
            case BundleFormat.Manifest2019:
                return new Manifest2019AssetLoader();
            case BundleFormat.Kelvin:
                return new KelvinAssetLoader();
            case BundleFormat.SuperBundleManifest:
                return new ManifestAssetLoader();
            default:
                throw new ArgumentException("Not valid AssetLoader.");
        }
    }

    #region -- AddingAssets --

    internal static void AddEbx(EbxAssetEntry entry, int bundleId)
    {
        if (s_ebxNameMapping.TryGetValue(entry.Name, out EbxAssetEntry? existing))
        {
            if (entry.Sha1 == existing.Sha1)
            {
                // assets coming from dlc in dai are always non cas, sometimes they are also in patch, then the sha1 doesnt match up anymore and the basesha1 is the one of the dlc
                // so my guess would be that it patches the asset from the dlc, hopefully no issues arise from using the asset from patch here

                existing.AddFileInfo(entry.FileInfo);
            }

            existing.Bundles.Add(bundleId);
        }
        else
        {
            entry.Bundles.Add(bundleId);
            s_ebxNameMapping.Add(entry.Name, entry);
        }
    }

    internal static void AddRes(ResAssetEntry entry, int bundleId)
    {
        if (s_resNameMapping.TryGetValue(entry.Name, out ResAssetEntry? existing))
        {
            if (entry.Sha1 == existing.Sha1)
            {
                // assets coming from dlc in dai are always non cas, sometimes they are also in patch, then the sha1 doesnt match up anymore and the basesha1 is the one of the dlc
                // so my guess would be that it patches the asset from the dlc, hopefully no issues arise from using the asset from patch here

                existing.AddFileInfo(entry.FileInfo);
            }

            existing.Bundles.Add(bundleId);
        }
        else
        {
            if (entry.ResRid != 0)
            {
                if (!s_resRidMapping.TryAdd(entry.ResRid, entry))
                {
                    FrostyLogger.Logger.LogWarning($"Duplicate ResRid using {s_resRidMapping[entry.ResRid].Name} instead of {entry.Name}");
                    return;
                }
            }
            entry.Bundles.Add(bundleId);
            s_resNameMapping.Add(entry.Name, entry);
        }
    }

    internal static void AddChunk(ChunkAssetEntry entry, int bundleId)
    {
        if (s_chunkGuidMapping.TryGetValue(entry.Id, out ChunkAssetEntry? existing))
        {
            if (existing.LogicalSize == 0)
            {
                // this chunk was first added as a superbundle chunk, so add logical offset/size and sha1
                existing.Sha1 = entry.Sha1;
                existing.LogicalOffset = entry.LogicalOffset;
                existing.LogicalSize = entry.LogicalSize;
                existing.OriginalSize = entry.OriginalSize;
            }

            if (entry.Sha1 == existing.Sha1)
            {
                // assets coming from dlc in dai are always non cas, sometimes they are also in patch, then the sha1 doesnt match up anymore and the basesha1 is the one of the dlc
                // so my guess would be that it patches the asset from the dlc, hopefully no issues arise from using the asset from patch here

                existing.AddFileInfo(entry.FileInfo);
            }

            existing.Bundles.Add(bundleId);
        }
        else
        {
            entry.Bundles.Add(bundleId);
            s_chunkGuidMapping.Add(entry.Id, entry);
        }
    }

    /// <summary>
    /// Adds Chunk contained in the toc of a SuperBundle to the AssetManager.
    /// This will override any location of where an already processed chunk was stored,
    /// so that TextureChunks which are stored in Bundles have the correct data.
    /// </summary>
    /// <param name="entry">The <see cref="ChunkAssetEntry"/> of the Chunk.</param>
    internal static void AddSuperBundleChunk(ChunkAssetEntry entry)
    {
        if (s_chunkGuidMapping.TryGetValue(entry.Id, out ChunkAssetEntry? existing))
        {
            // add existing Bundles
            entry.Bundles.UnionWith(existing.Bundles);

            if (existing.FileInfo is not null)
            {
                entry.AddFileInfo(existing.FileInfo);
            }

            // add logicalOffset/Size, since those are only stored in bundles
            entry.LogicalOffset = existing.LogicalOffset;
            entry.LogicalSize = existing.LogicalSize;
            entry.OriginalSize = existing.OriginalSize;

            // add Sha1, since its only stored in bundles for some formats
            entry.Sha1 = existing.Sha1;

            // merge SuperBundleInstallChunks
            entry.SuperBundleInstallChunks.UnionWith(existing.SuperBundleInstallChunks);

            s_chunkGuidMapping[entry.Id] = entry;
        }
        else
        {
            s_chunkGuidMapping.Add(entry.Id, entry);
        }
    }

    #endregion

    #region -- Cache --

    private static void DoEbxIndexing()
    {
        if (s_ebxGuidMapping.Count > 0)
        {
            return;
        }

        foreach (EbxAssetEntry entry in s_ebxNameMapping.Values)
        {
            if (entry.FileInfo is null)
            {
                s_ebxNameMapping.Remove(entry.Name);
                FrostyLogger.Logger.LogWarning($"Skipping EBX \"{entry.Name}\" due to no FileInfo.");
                continue;
            }

            using (BlockAccessor accessor = new(GetAsset(entry)))
            {
                BaseEbxReader reader = BaseEbxReader.CreateReader(accessor);
                entry.Type = reader.GetRootType();
                entry.Guid = reader.GetPartitionGuid();

                entry.DependentAssets.UnionWith(reader.GetDependencies());

                if (s_ebxGuidMapping.TryGetValue(entry.Guid, out EbxAssetEntry? other))
                {
                    // happens when they changed the name when patching it

                    // since we load patch superbundles first the first one should be correct most of the time, hopefully not too many issues arise bc of this
                    FrostyLogger.Logger.LogWarning($"Removing EBX \"{entry.Name}\" with same GUID as \"{other.Name}\"");

                    s_ebxNameMapping.Remove(entry.Name);
                }
                else
                {
                    s_ebxGuidMapping.Add(entry.Guid, entry);

                    if (TypeLibrary.IsSameOrSubclassOf(entry.Type, "TypeInfoAsset"))
                    {
                        EbxPartition asset = reader.ReadPartition<EbxPartition>();
                        TypeLibrary.AddTypeInfoAsset(asset.PrimaryInstanceGuid, asset.PrimaryInstance);
                    }
                }
            }

            // Manifest AssetLoader has stripped the bundle names, so we need to figure out the ui bundles, since the ebx are not in the bundle with the same name
            if (FileSystemManager.BundleFormat == BundleFormat.SuperBundleManifest &&
                (TypeLibrary.IsSameOrSubclassOf(entry.Type, "UIItemDescriptionAsset") ||
                 TypeLibrary.IsSameOrSubclassOf(entry.Type, "UIMetaDataAsset")))
            {
                string name = $"{FileSystemManager.GamePlatform}/{entry.Name}_bundle";
                string hash = Fnv1.HashString(name, true).ToString("X8");

                BundleInfo? bundle = s_bundleMapping.Values.FirstOrDefault(b => b.Name == hash);
                if (bundle is not null)
                {
                    UpdateBundle(name, bundle);
                }
            }
        }

        foreach (ResAssetEntry entry in s_resNameMapping.Values)
        {
            if (entry.FileInfo is null)
            {
                s_resNameMapping.Remove(entry.Name);
                FrostyLogger.Logger.LogWarning($"Skipping res \"{entry.Name}\", bc it has no FileInfo!");
            }
        }

        int a = 0;
        foreach (ChunkAssetEntry entry in s_chunkGuidMapping.Values)
        {
            if (entry.FileInfo is null)
            {
                s_chunkGuidMapping.Remove(entry.Id);
                FrostyLogger.Logger.LogWarning($"Skipping chunk {entry.Id}, bc it has no FileInfo!");
            }
            else if (entry.LogicalSize == 0)
            {
                a++;
                entry.OriginalSize = entry.FileInfo.GetOriginalSize();
                entry.LogicalSize = (uint)entry.OriginalSize;
            }
        }
        FrostyLogger.Logger.LogInformation($"Had to resolve OriginalSize for {a} chunks");
    }

    private static bool ReadCache(out List<EbxAssetEntry> prePatchEbx, out List<ResAssetEntry> prePatchRes, out List<ChunkAssetEntry> prePatchChunks)
    {
        prePatchEbx = new List<EbxAssetEntry>();
        prePatchRes = new List<ResAssetEntry>();
        prePatchChunks = new List<ChunkAssetEntry>();

        if (!File.Exists($"{FileSystemManager.CacheName}.cache"))
        {
            return false;
        }

        bool isPatched = false;

        using (DataAccessor accessor = new(new FileStream($"{FileSystemManager.CacheName}.cache", FileMode.Open, FileAccess.Read)))
        {
            ulong magic = accessor.ReadUInt64();
            if (magic != c_cacheMagic)
            {
                return false;
            }

            uint version = accessor.ReadUInt32();
            if (version != c_cacheVersion)
            {
                return false;
            }

            int profileNameHash = accessor.ReadInt32();
            if (profileNameHash != Fnv1.HashString(ProfilesLibrary.ProfileName, true))
            {
                return false;
            }

            uint head = accessor.ReadUInt32();
            if (head != FileSystemManager.Head)
            {
                isPatched = true;
            }

            int bundleCount = accessor.ReadInt32();
            for (int i = 0; i < bundleCount; i++)
            {
                string name = accessor.ReadNullTerminatedString();
                string sbIcName = accessor.ReadNullTerminatedString();
                if (!isPatched)
                {
                    SuperBundleInstallChunk sbIc = FileSystemManager.GetSuperBundleInstallChunk(sbIcName);
                    AddBundle(name, sbIc);
                }
            }

            FrostyLogger.Logger.LogInformation("Loading EBX from cache");
            int ebxCount = accessor.ReadInt32();
            for (int i = 0; i < ebxCount; i++)
            {
                FrostyLogger.Progress?.Report(i / (double)ebxCount);
                string name = accessor.ReadNullTerminatedString();

                EbxAssetEntry entry = new(name, accessor.ReadSha1(), accessor.ReadInt64())
                {
                    Guid = accessor.ReadGuid(),
                    Type = accessor.ReadNullTerminatedString()
                };

                entry.AddFileInfo(IFileInfo.Deserialize(accessor));

                int numBundles = accessor.ReadInt32();
                for (int j = 0; j < numBundles; j++)
                {
                    entry.Bundles.Add(accessor.ReadInt32());
                }

                if (isPatched)
                {
                    prePatchEbx.Add(entry);
                }
                else
                {
                    s_ebxGuidMapping.Add(entry.Guid, entry);
                    s_ebxNameMapping.Add(entry.Name, entry);
                }
            }

            FrostyLogger.Logger.LogInformation("Loading RES from cache");
            int resCount = accessor.ReadInt32();
            for (int i = 0; i < resCount; i++)
            {
                FrostyLogger.Progress?.Report(i / (double)resCount);
                string name = accessor.ReadNullTerminatedString();

                ResAssetEntry entry = new(name, accessor.ReadSha1(), accessor.ReadInt64(),
                    accessor.ReadUInt64(), accessor.ReadUInt32(), accessor.ReadBytes(accessor.ReadInt32()));

                entry.AddFileInfo(IFileInfo.Deserialize(accessor));

                int numBundles = accessor.ReadInt32();
                for (int j = 0; j < numBundles; j++)
                {
                    entry.Bundles.Add(accessor.ReadInt32());
                }

                if (isPatched)
                {
                    prePatchRes.Add(entry);
                }
                else
                {
                    if (entry.ResRid != 0)
                    {
                        s_resRidMapping.Add(entry.ResRid, entry);
                    }
                    s_resNameMapping.Add(name, entry);
                }
            }

            FrostyLogger.Logger.LogInformation("Loading chunks from cache");
            int chunkCount = accessor.ReadInt32();
            for (int i = 0; i < chunkCount; i++)
            {
                FrostyLogger.Progress?.Report(i / (double)chunkCount);
                ChunkAssetEntry entry = new(accessor.ReadGuid(), accessor.ReadSha1(),
                    accessor.ReadUInt32(), accessor.ReadUInt32());

                entry.AddFileInfo(IFileInfo.Deserialize(accessor));

                int numSuperBundles = accessor.ReadInt32();
                for (int j = 0; j < numSuperBundles; j++)
                {
                    entry.SuperBundleInstallChunks.Add(accessor.ReadInt32());
                }

                int numBundles = accessor.ReadInt32();
                for (int j = 0; j < numBundles; j++)
                {
                    entry.Bundles.Add(accessor.ReadInt32());
                }

                if (isPatched)
                {
                    prePatchChunks.Add(entry);
                }
                else
                {
                    s_chunkGuidMapping.Add(entry.Id, entry);
                }
            }

            TypeLibrary.ReadCache(accessor);
        }

        return !isPatched;
    }

    private static void WriteCache()
    {
        FileInfo fi = new($"{FileSystemManager.CacheName}.cache");
        Directory.CreateDirectory(fi.DirectoryName!);

        using (DataAccessor accessor = new(new FileStream(fi.FullName, FileMode.Create, FileAccess.Write)))
        {
            accessor.WriteUInt64(c_cacheMagic);
            accessor.WriteUInt32(c_cacheVersion);

            accessor.WriteInt32(Fnv1.HashString(ProfilesLibrary.ProfileName, true));
            accessor.WriteUInt32(FileSystemManager.Head);

            accessor.WriteInt32(s_bundleMapping.Count);
            foreach (BundleInfo bundle in s_bundleMapping.Values)
            {
                accessor.WriteNullTerminatedString(bundle.Name);
                accessor.WriteNullTerminatedString(bundle.Parent.Name);
            }

            accessor.WriteInt32(s_ebxNameMapping.Count);
            foreach (EbxAssetEntry entry in s_ebxNameMapping.Values)
            {
                accessor.WriteNullTerminatedString(entry.Name);

                accessor.WriteSha1(entry.Sha1);
                accessor.WriteInt64(entry.OriginalSize);

                accessor.WriteGuid(entry.Guid);
                accessor.WriteNullTerminatedString(entry.Type);

                IFileInfo.Serialize(accessor, entry.FileInfo!);

                accessor.WriteInt32(entry.Bundles.Count);
                foreach (int bundleId in entry.Bundles)
                {
                    accessor.WriteInt32(bundleId);
                }
            }

            accessor.WriteInt32(s_resNameMapping.Count);
            foreach (ResAssetEntry entry in s_resNameMapping.Values)
            {
                accessor.WriteNullTerminatedString(entry.Name);

                accessor.WriteSha1(entry.Sha1);
                accessor.WriteInt64(entry.OriginalSize);

                accessor.WriteUInt64(entry.ResRid);
                accessor.WriteUInt32((uint)entry.ResType);
                accessor.WriteInt32(entry.ResMeta.Length);
                accessor.Write(entry.ResMeta, 0, entry.ResMeta.Length);

                IFileInfo.Serialize(accessor, entry.FileInfo!);

                accessor.WriteInt32(entry.Bundles.Count);
                foreach (int bundleId in entry.Bundles)
                {
                    accessor.WriteInt32(bundleId);
                }
            }

            accessor.WriteInt32(s_chunkGuidMapping.Count);
            foreach (ChunkAssetEntry entry in s_chunkGuidMapping.Values)
            {
                accessor.WriteGuid(entry.Id);

                accessor.WriteSha1(entry.Sha1);

                accessor.WriteUInt32(entry.LogicalOffset);
                accessor.WriteUInt32(entry.LogicalSize);

                IFileInfo.Serialize(accessor, entry.FileInfo!);

                accessor.WriteInt32(entry.SuperBundleInstallChunks.Count);
                foreach (int superBundleId in entry.SuperBundleInstallChunks)
                {
                    accessor.WriteInt32(superBundleId);
                }

                accessor.WriteInt32(entry.Bundles.Count);
                foreach (int bundleId in entry.Bundles)
                {
                    accessor.WriteInt32(bundleId);
                }
            }

            TypeLibrary.WriteCache(accessor);
        }
    }

    #endregion
}