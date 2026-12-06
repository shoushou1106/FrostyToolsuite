using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;

using Frosty.Data.DbObjects;
using Frosty.Data.IO.Compression;
using Frosty.Data.IO;
using Frosty.Data.Managers.Entries;
using Frosty.Data.Managers.Infos;
using Frosty.Data.Managers;
using Frosty.Data.Profiles;
using Frosty.Data.Utils;
using Frosty.Data;
using Frosty.Modding.Mod.Resources;
using Frosty.Toolkit.IO;
using Microsoft.Extensions.Logging;

namespace Frosty.Modding.Mod;

public class ModUpdater
{
    private static readonly Dictionary<int, HashSet<int>> s_bundleMapping = new();
    private static readonly Dictionary<int, SuperBundleInstallChunk> s_superBundleMapping = new();

    public static bool UpdateMod(string inPath, string inNewPath)
    {
        (BaseModResource[], Block<byte>[], FrostyModDetails, uint)? mod;

        string extension = Path.GetExtension(inPath);

        bool isDaiMod = false;
        if (extension == ".daimod")
        {
            isDaiMod = true;
        }
        else if (extension != ".fbmod")
        {
            FrostyLogger.Logger.LogError("Mod needs to be a .fbmod or .daimod file.");
            return false;
        }

        if (s_bundleMapping.Count == 0)
        {
            foreach (BundleInfo bundle in AssetManager.EnumerateBundleInfos())
            {
                int hash = Fnv1.HashString(bundle.Name, true);
                s_bundleMapping.TryAdd(hash, new HashSet<int>());
                s_bundleMapping[hash].Add(bundle.Id);
            }

            // v1 used a chunks bundle to add chunks to the superbundle we dont need that, so just add an empty collection
            s_bundleMapping.Add(Fnv1.HashString("chunks"), new HashSet<int>());
        }

        if (s_superBundleMapping.Count == 0)
        {
            if (FileSystemManager.BundleFormat == BundleFormat.SuperBundleManifest)
            {
                s_superBundleMapping.Add(Fnv1a.HashString("<none>"),
                    FileSystemManager.GetSuperBundle(FileSystemManager.DefaultInstallChunk!.SuperBundles.First())
                        .InstallChunks[0]);
            }
            else
            {
                foreach (SuperBundleInfo superBundle in FileSystemManager.EnumerateSuperBundles())
                {
                    int hash = Fnv1a.HashString(superBundle.Name, true);
                    foreach (SuperBundleInstallChunk sbIc in superBundle.InstallChunks)
                    {
                        s_superBundleMapping.Add(hash, sbIc);
                        break;
                    }
                }
            }
        }

        using (BlockAccessor accessor = BlockAccessor.FromFile(inPath, false))
        {
            if (isDaiMod)
            {
                // ancient daimods from the daimodmaker
                mod = ConvertDaiMod(accessor);
            }
            else if (FrostyMod.Magic != accessor.ReadUInt64())
            {
                // legacy frosty mod format, it used a DbObject
                accessor.Position = 0;
                mod = UpdateLegacyFormat(accessor, inPath.Replace(".fbmod", string.Empty));
            }
            else
            {
                // binary frosty mod format
                mod = UpdateNewFormat(accessor);
            }
        }

        if (mod is null)
        {
            return false;
        }

        FrostyMod.Save(inNewPath, mod.Value.Item1, mod.Value.Item2, mod.Value.Item3, mod.Value.Item4);

        foreach (Block<byte> block in mod.Value.Item2)
        {
            block.Dispose();
        }

        FrostyLogger.Logger.LogInformation("Successfully updated mod to newest format version.");
        return true;
    }

    private static (BaseModResource[], Block<byte>[], FrostyModDetails, uint)? UpdateNewFormat(DataAccessor inAccessor)
    {
        uint version = inAccessor.ReadUInt32();

        long dataOffset = inAccessor.ReadInt64();
        int dataCount = inAccessor.ReadInt32();

        if (!ProfilesLibrary.ProfileName.Equals(inAccessor.ReadSizedString(), StringComparison.OrdinalIgnoreCase))
        {
            FrostyLogger.Logger.LogError("Mod was not made for this profile");
            return null;
        }

        uint head = inAccessor.ReadUInt32();

        FrostyModDetails modDetails = new(inAccessor.ReadNullTerminatedString(), inAccessor.ReadNullTerminatedString(),
            inAccessor.ReadNullTerminatedString(), inAccessor.ReadNullTerminatedString(),
            inAccessor.ReadNullTerminatedString(), version > 4 ? inAccessor.ReadNullTerminatedString() : string.Empty);

        FrostyLogger.Logger.LogInformation(
            $"Converting fbmod (v{version}) \"{modDetails.Title}\" to fbmod (v{FrostyMod.Version})");

        int resourceCount = inAccessor.ReadInt32();
        BaseModResource[] resources = new BaseModResource[resourceCount];
        for (int i = 0; i < resourceCount; i++)
        {
            ModResourceType type = (ModResourceType)inAccessor.ReadByte();
            (int ResourceIndex, string Name, Sha1 Sha1, long OriginalSize, int HandlerHash, string UserData,
                IEnumerable<int> BundlesToAdd, bool HasBundleToAdd) baseResource;
            BaseModResource.ResourceFlags flags;
            switch (type)
            {
                case ModResourceType.Embedded:
                    baseResource = ReadBaseModResource(inAccessor, version);
                    resources[i] = new EmbeddedModResource(baseResource.ResourceIndex, baseResource.Name);
                    break;
                case ModResourceType.Bundle:
                    baseResource = ReadBaseModResource(inAccessor, version);
                    inAccessor.ReadNullTerminatedString();
                    int superBundleHash = inAccessor.ReadInt32();
                    SuperBundleInstallChunk sbIc = s_superBundleMapping[superBundleHash];
                    int bundleHash = Fnv1.HashString(baseResource.Name + sbIc.Name, true);
                    s_bundleMapping.Add(Fnv1.HashString(baseResource.Name, true), new HashSet<int>
                    {
                        bundleHash
                    });

                    resources[i] = new BundleModResource(baseResource.Name, bundleHash, sbIc.Id);
                    break;
                case ModResourceType.Ebx:
                    baseResource = ReadBaseModResource(inAccessor, version);

                    // we now store ebx names the same way they are stored in the bundle, so all lowercase
                    baseResource.Name = baseResource.Name.ToLower();

                    flags = AssetManager.GetEbxAssetEntry(baseResource.Name) is null
                        ? BaseModResource.ResourceFlags.IsAdded
                        : 0;

                    resources[i] = new EbxModResource(baseResource.ResourceIndex, baseResource.Name, baseResource.Sha1,
                        baseResource.OriginalSize, flags, baseResource.HandlerHash, baseResource.UserData,
                        baseResource.BundlesToAdd, Enumerable.Empty<int>());
                    break;
                case ModResourceType.Res:
                    baseResource = ReadBaseModResource(inAccessor, version);
                    flags = AssetManager.GetResAssetEntry(baseResource.Name) is null
                        ? BaseModResource.ResourceFlags.IsAdded
                        : 0;

                    resources[i] = new ResModResource(baseResource.ResourceIndex, baseResource.Name, baseResource.Sha1,
                        baseResource.OriginalSize, flags, baseResource.HandlerHash, baseResource.UserData,
                        baseResource.BundlesToAdd, Enumerable.Empty<int>(), inAccessor.ReadUInt32(),
                        inAccessor.ReadUInt64(), inAccessor.ReadBytes(inAccessor.ReadInt32()));
                    break;
                case ModResourceType.Chunk:
                    baseResource = ReadBaseModResource(inAccessor, version);
                    uint rangeStart = inAccessor.ReadUInt32();
                    uint rangeEnd = inAccessor.ReadUInt32();
                    uint logicalOffset = inAccessor.ReadUInt32();
                    uint logicalSize = inAccessor.ReadUInt32();
                    int h32 = inAccessor.ReadInt32();
                    int firstMip = inAccessor.ReadInt32();

                    if (version > 5)
                    {
                        int count = inAccessor.ReadInt32();
                        inAccessor.Position += count * 4;
                    }

                    flags = FixChunk(baseResource.ResourceIndex, baseResource.HasBundleToAdd, Guid.Parse(baseResource.Name),
                        ref logicalOffset, ref logicalSize, ref rangeStart, ref rangeEnd, ref firstMip,
                        out IEnumerable<int> superBundlesToAdd);

                    resources[i] = new ChunkModResource(baseResource.ResourceIndex, baseResource.Name,
                        baseResource.Sha1, baseResource.OriginalSize, flags, baseResource.HandlerHash,
                        baseResource.UserData, baseResource.BundlesToAdd, Enumerable.Empty<int>(), rangeStart, rangeEnd,
                        logicalOffset, logicalSize, h32, firstMip, superBundlesToAdd, Enumerable.Empty<int>());
                    break;
                default:
                    throw new Exception("Unexpected mod resource type");
            }
        }

        Block<byte>[] data = new Block<byte>[dataCount];
        inAccessor.Position = dataOffset;
        for (int i = 0; i < dataCount; i++)
        {
            long offset = inAccessor.ReadInt64();
            int size = (int)inAccessor.ReadInt64();

            long curPos = inAccessor.Position;
            Block<byte> block = Block<byte>.CreateUninitialized(size);
            inAccessor.Position = dataOffset + dataCount * 16 + offset;
            inAccessor.ReadExactly(block);
            data[i] = block;
            inAccessor.Position = curPos;
        }

        return (resources, data, modDetails, head);
    }

    private static (BaseModResource[], Block<byte>[], FrostyModDetails, uint)? UpdateLegacyFormat(DataAccessor inAccessor,
        string modName)
    {
        DbObjectDict? mod = DbObject.Deserialize(inAccessor)?.AsDict();
        if (mod is null)
        {
            FrostyLogger.Logger.LogError("Not a valid DbObject format fbmod");
            return null;
        }

        if (!ProfilesLibrary.ProfileName.Equals(mod.AsString("gameProfile"), StringComparison.OrdinalIgnoreCase))
        {
            FrostyLogger.Logger.LogError("Mod was not made for this profile");
            return null;
        }

        int version = int.Parse(mod.AsString("magic").Remove(0, 6));

        if (version > 2)
        {
            // we just ignore the converted daimods from v1.0.6.2, user should import the original daimod
            FrostyLogger.Logger.LogError(
                "This mod was converted from a daimod in an older version of frosty, please update the original daimod instead");
            return null;
        }

        FrostyModDetails modDetails = new(mod.AsString("title"), mod.AsString("author"), mod.AsString("category"),
            mod.AsString("version"), mod.AsString("description"), string.Empty);

        FrostyLogger.Logger.LogInformation(
            $"Converting legacy fbmod (v{version}) \"{modDetails.Title}\" to fbmod (v{FrostyMod.Version})");

        if (modDetails.Description.Contains("(Converted from .daimod)"))
        {
            FrostyLogger.Logger.LogError(
                "This mod was converted from a daimod in an older version of frosty, please update the original daimod instead");
            return null;
        }

        Dictionary<int, (HashSet<int>, HashSet<int>)> bundles = new();
        foreach (DbObject actionObj in mod.AsList("actions"))
        {
            DbObjectDict action = actionObj.AsDict();
            string bundleName = action.AsString("bundle");

            if (bundleName == "chunks")
            {
                // not sure if the old format actually used the chunks bundle, but just to be sure we skip
                continue;
            }

            int bundleHash = Fnv1.HashString(bundleName, true);
            string type = action.AsString("type");
            int resourceId = action.AsInt("resourceId");

            switch (type)
            {
                case "modify":
                    // we dont really need to do anything since we get the modified bundles through the AssetManager when applying mods
                    break;
                case "add":
                    bundles.TryAdd(resourceId, (new HashSet<int>(), new HashSet<int>()));
                    bundles[resourceId].Item1.UnionWith(s_bundleMapping[bundleHash]);
                    break;
                case "remove":
                    bundles.TryAdd(resourceId, (new HashSet<int>(), new HashSet<int>()));
                    bundles[resourceId].Item2.UnionWith(s_bundleMapping[bundleHash]);
                    break;
            }
        }

        int id = 0, resourceIndex = -1;

        DbObjectList resourcesList = mod.AsList("resources");
        List<BaseModResource> resources = new(resourcesList.Count);
        List<Block<byte>> data = new(resourcesList.Count);
        Dictionary<int, BlockAccessor> archiveStreams = new();

        // create mandatory resources for icon and 4 screenshots
        int index = mod.AsInt("icon", -1);
        if (index != -1)
        {
            DbObjectDict icon = resourcesList[index].AsDict();
            resourceIndex = ReadArchive(data, archiveStreams, icon, modName);
        }

        resources.Add(new EmbeddedModResource(resourceIndex, "Icon"));

        resourceIndex = -1;
        DbObjectList screenshots = mod.AsList("screenshots");
        for (int j = 0; j < 4; j++)
        {
            if (j < screenshots.Count)
            {
                index = screenshots[j].AsInt();
                if (index != -1)
                {
                    resourceIndex = ReadArchive(data, archiveStreams, resourcesList[index].AsDict(), modName);
                }
                else
                {
                    resourceIndex = -1;
                }
            }

            resources.Add(new EmbeddedModResource(resourceIndex, $"Screenshot{j}"));
        }

        resourceIndex = -1;
        foreach (DbObject resourceObj in resourcesList)
        {
            DbObjectDict resource = resourceObj.AsDict();
            string type = resource.AsString("type");
            string name = resource.AsString("name");
            Sha1 sha1 = resource.AsSha1("sha1");

            IEnumerable<int> bundlesToAdd;
            IEnumerable<int> bundlesToRemove;
            bool hasBundlesToAdd = false;
            if (bundles.TryGetValue(id, out (HashSet<int>, HashSet<int>) b))
            {
                bundlesToAdd = b.Item1;
                bundlesToRemove = b.Item2;
                hasBundlesToAdd = b.Item1.Count > 0;
            }
            else
            {
                bundlesToAdd = Enumerable.Empty<int>();
                bundlesToRemove = Enumerable.Empty<int>();
            }

            if (type != "embedded")
            {
                resourceIndex = ReadArchive(data, archiveStreams, resource, modName);
            }

            switch (type)
            {
                case "superbundle":
                    // not supported yet
                    break;
                case "bundle":
                {
                    int superBundleHash = Fnv1.HashString(resource.AsString("sb"), true);
                    SuperBundleInstallChunk sbIc = s_superBundleMapping[superBundleHash];
                    int bundleHash = Fnv1.HashString(name + sbIc.Name, true);
                    s_bundleMapping.Add(Fnv1.HashString(name, true), new HashSet<int>
                    {
                        bundleHash
                    });

                    resources.Add(new BundleModResource(name, bundleHash, sbIc.Id));
                    break;
                }
                case "ebx":
                {
                    BaseModResource.ResourceFlags flags = AssetManager.GetEbxAssetEntry(name) is null
                        ? BaseModResource.ResourceFlags.IsAdded
                        : 0;
                    resources.Add(new EbxModResource(resourceIndex, name, sha1, resource.AsLong("uncompressedSize"),
                        flags, 0, string.Empty, bundlesToAdd, bundlesToRemove));
                    break;
                }
                case "res":
                {
                    BaseModResource.ResourceFlags flags = AssetManager.GetResAssetEntry(name) is null
                        ? BaseModResource.ResourceFlags.IsAdded
                        : 0;
                    resources.Add(new ResModResource(resourceIndex, name, sha1, resource.AsLong("uncompressedSize"),
                        flags, 0, string.Empty, bundlesToAdd, bundlesToRemove, resource.AsUInt("resType"),
                        resource.AsULong("resRid"), resource.AsBlob("resMeta")));
                    break;
                }
                case "chunk":
                {
                    Guid chunkId = Guid.Parse(name);

                    uint rangeStart = resource.AsUInt("rangeStart");
                    uint rangeEnd = resource.AsUInt("rangeEnd");
                    uint logicalOffset = resource.AsUInt("logicalOffset");
                    uint logicalSize = resource.AsUInt("logicalSize");
                    int h32 = resource.AsInt("h32");
                    int firstMip = resource.AsInt("firstMip", -1);

                    if (version < 2)
                    {
                        // previous mod format versions had no action listed for toc chunk changes
                        // so now have to manually add an action for it.


                        // new code requires first mip to be set to modify range values, however
                        // old mods didnt modify this. So lets force it, hopefully not too many
                        // issues result from this.
                        firstMip = 0;
                    }

                    BaseModResource.ResourceFlags flags = FixChunk(resourceIndex, hasBundlesToAdd, chunkId,
                        ref logicalOffset, ref logicalSize, ref rangeStart, ref rangeEnd, ref firstMip,
                        out IEnumerable<int> superBundlesToAdd);

                    resources.Add(new ChunkModResource(resourceIndex, name, sha1, resource.AsLong("uncompressedSize"),
                        flags, 0, string.Empty, bundlesToAdd, bundlesToRemove, rangeStart, rangeEnd, logicalOffset,
                        logicalSize, h32, firstMip, superBundlesToAdd, Enumerable.Empty<int>()));
                    break;
                }
            }

            id++;
        }

        foreach (BlockAccessor accessor in archiveStreams.Values)
        {
            accessor.Dispose();
        }

        return (resources.ToArray(), data.ToArray(), modDetails, mod.AsUInt("gameVersion"));
    }

    private static (BaseModResource[], Block<byte>[], FrostyModDetails, uint)? ConvertDaiMod(BlockAccessor inAccessor)
    {
        if (inAccessor.ReadFixedSizedString(8) != "DAIMODV2")
        {
            FrostyLogger.Logger.LogError("Not a valid daimod");
            return null;
        }

        if (!ProfilesLibrary.IsLoaded(ProfileVersion.DragonAgeInquisition))
        {
            FrostyLogger.Logger.LogError("Mod was not made for this profile");
            return null;
        }

        inAccessor.ReadInt32(); // unk (version idk)
        inAccessor.ReadNullTerminatedString(); // name
        string xml = inAccessor.ReadNullTerminatedString();
        inAccessor.ReadNullTerminatedString(); // code

        XmlDocument doc = new();
        doc.LoadXml(xml);

        XmlElement? mod = doc["daimod"];
        if (mod is null)
        {
            FrostyLogger.Logger.LogError("Not a valid daimod");
            return null;
        }

        // create mod details
        XmlElement? detailsElem = mod["details"];
        FrostyModDetails details = new(detailsElem?["name"]?.InnerText ?? string.Empty,
            detailsElem?["author"]?.InnerText ?? string.Empty, "DAI Mods",
            detailsElem?["version"]?.InnerText ?? string.Empty,
            "Converted from DAI Mod\n" + detailsElem?["description"]?.InnerText, string.Empty);

        FrostyLogger.Logger.LogInformation(
            $"Converting daimod \"{details.Title}\" to fbmod (v{FrostyMod.Version})");

        // get bundle actions
        Dictionary<int, (HashSet<int>, HashSet<int>)> bundles = new();
        Dictionary<int, HashSet<int>> hackBundles = new();
        XmlElement? bundlesElem = mod["bundles"];
        if (bundlesElem is not null)
        {
            foreach (XmlElement bundle in bundlesElem)
            {
                string bundleName = bundle.GetAttribute("name");
                int bundleHash = Fnv1.HashString(bundleName, true);
                string action = bundle.GetAttribute("action");

                XmlElement? entries = bundle["entries"];
                if (entries is null)
                {
                    continue;
                }

                foreach (XmlElement entry in entries)
                {
                    if (!int.TryParse(entry.GetAttribute("id"), out int index))
                    {
                        continue;
                    }
                    switch (action)
                    {
                        case "modify":
                            // modify the bundle, the asset was either removed, added or modified depending on its own action
                            bundles.TryAdd(index, (new HashSet<int>(), new HashSet<int>()));
                            bundles[index].Item1.UnionWith(s_bundleMapping[bundleHash]);
                            break;
                    }
                }
            }
        }

        XmlElement? resourcesElem = mod["resources"];
        List<BaseModResource> resources =
            new(5 + resourcesElem?.ChildNodes.Count ?? 0) { new EmbeddedModResource(-1, "Icon") };

        for (int i = 1; i < 5; i++)
        {
            resources.Add(new EmbeddedModResource(-1, $"Screenshot{i}"));
        }

        Span<byte> guidBytes = stackalloc byte[0x10];
        if (resourcesElem is not null)
        {
            int index = 0;
            foreach (XmlElement resource in resourcesElem)
            {
                string resourceName = resource.GetAttribute("name");
                string type = resource.GetAttribute("type");
                string action = resource.GetAttribute("action");
                if (!int.TryParse(resource.GetAttribute("resourceId"), out int resourceId))
                {
                    resourceId = -1;
                }
                Sha1 sha1 = resource.HasAttribute("sha1") ? new Sha1(resource.GetAttribute("sha1")) : Sha1.Zero;

                if (action == "remove")
                {
                    // we dont really need to remove the chunks
                    index++;
                    continue;
                }

                bool hasBundlesToAdd = false;
                IEnumerable<int> bundlesToAdd;
                IEnumerable<int> bundlesToRemove;
                if (action == "add" && bundles.TryGetValue(index, out (HashSet<int>, HashSet<int>) b))
                {
                    bundlesToAdd = b.Item1;
                    bundlesToRemove = b.Item2;
                    hasBundlesToAdd = b.Item1.Count > 0;
                }
                else
                {
                    bundlesToAdd = Enumerable.Empty<int>();
                    bundlesToRemove = Enumerable.Empty<int>();
                }

                long.TryParse(resource.GetAttribute("originalSize"), out long originalSize);

                switch (type)
                {
                    case "ebx":
                    {
                        BaseModResource.ResourceFlags flags = AssetManager.GetEbxAssetEntry(resourceName) is null
                            ? BaseModResource.ResourceFlags.IsAdded
                            : 0;

                        Debug.Assert(flags.HasFlag(BaseModResource.ResourceFlags.IsAdded) == (action == "add"));

                        resources.Add(new EbxModResource(resourceId, resourceName, sha1, originalSize, flags, 0,
                            string.Empty, bundlesToAdd, bundlesToRemove));
                        break;
                    }
                    case "res":
                    {
                        BaseModResource.ResourceFlags flags = AssetManager.GetResAssetEntry(resourceName) is null
                            ? BaseModResource.ResourceFlags.IsAdded
                            : 0;

                        Debug.Assert(flags.HasFlag(BaseModResource.ResourceFlags.IsAdded) == (action == "add"));

                        ReadOnlySpan<char> resMetaString = resource.GetAttribute("meta");
                        byte[] resMeta = new byte[0x10];
                        for (int i = 0; i < resMeta.Length; i++)
                        {
                            resMeta[i] = byte.Parse(resMetaString.Slice(i * 2, 2), NumberStyles.HexNumber);
                        }

                        // some textures dont store the correct originalSize so just fix them manually since they all have the same size
                        uint resType = (uint)int.Parse(resource.GetAttribute("resType"));
                        if ((ResourceType)resType == ResourceType.DxTexture && originalSize != 128)
                        {
                            originalSize = 128;
                        }

                        resources.Add(new ResModResource(resourceId, resourceName, sha1, originalSize, flags, 0,
                            string.Empty, bundlesToAdd, bundlesToRemove, resType,
                            (ulong)long.Parse(resource.GetAttribute("resRid")), resMeta));
                        break;
                    }
                    case "chunk":
                    {
                        ReadOnlySpan<char> idString = resourceName;
                        for (int j = 0; j < guidBytes.Length; j++)
                        {
                            guidBytes[j] = byte.Parse(idString.Slice(j * 2, 2), NumberStyles.HexNumber);
                        }

                        Guid id = new(guidBytes);

                        uint rangeStart = uint.Parse(resource.GetAttribute("rangeStart"));
                        uint rangeEnd = uint.Parse(resource.GetAttribute("rangeEnd"));
                        uint logicalOffset = uint.Parse(resource.GetAttribute("logicalOffset"));
                        uint logicalSize = uint.Parse(resource.GetAttribute("logicalSize"));
                        int h32 = int.Parse(resource.GetAttribute("chunkH32"));

                        // they store the firstMip as DbObject so we need to parse it
                        ReadOnlySpan<char> meta = resource.GetAttribute("meta");
                        Block<byte> metaBytes = new(meta.Length / 2);
                        for (int i = 0; i < metaBytes.Size; i++)
                        {
                            metaBytes[i] = byte.Parse(meta.Slice(i * 2, 2), NumberStyles.HexNumber);
                        }

                        int firstMip;
                        using (BlockAccessor accessor = new(metaBytes))
                        {
                            firstMip = DbObject.Deserialize(accessor)?.AsInt() ?? -1;
                        }

                        BaseModResource.ResourceFlags flags = FixChunk(resourceId, hasBundlesToAdd, id,
                            ref logicalOffset, ref logicalSize, ref rangeStart, ref rangeEnd, ref firstMip,
                            out IEnumerable<int> superBundlesToAdd);

                        Debug.Assert(flags.HasFlag(BaseModResource.ResourceFlags.IsAdded) == (action == "add"));

                        resources.Add(new ChunkModResource(resourceId, id.ToString(), sha1, originalSize, flags, 0,
                            string.Empty, bundlesToAdd, bundlesToRemove, rangeStart, rangeEnd, logicalOffset,
                            logicalSize, h32, firstMip, superBundlesToAdd, Enumerable.Empty<int>()));
                        break;
                    }
                }
                index++;
            }
        }

        int dataCount = inAccessor.ReadInt32();
        Block<byte>[] data = new Block<byte>[dataCount];
        for (int i = 0; i < dataCount; i++)
        {
            Block<byte> buffer = Block<byte>.CreateUninitialized(inAccessor.ReadInt32());
            inAccessor.ReadExactly(buffer);
            data[i] = buffer;
        }

        return (resources.ToArray(), data, details, 0);
    }

    private static (int, string, Sha1, long, int, string, IEnumerable<int>, bool) ReadBaseModResource(DataAccessor inAccessor, uint version)
    {
        (int, string, Sha1, long, int, string, IEnumerable<int>, bool) retVal = default;

        retVal.Item1 = inAccessor.ReadInt32();

        retVal.Item2 = (version < 4 && retVal.Item1 != -1) || version > 3 ? inAccessor.ReadNullTerminatedString() : string.Empty;

        if (retVal.Item1 != -1)
        {
            retVal.Item3 = inAccessor.ReadSha1();
            retVal.Item4 = inAccessor.ReadInt64();
            inAccessor.Position += 1; // we discard the flags and just check with the AssetManager if the asset was added
            retVal.Item5 = inAccessor.ReadInt32();
            retVal.Item6 = version > 2 ? inAccessor.ReadNullTerminatedString() : string.Empty;
        }

        // prior to version 4, mods stored bundles the asset already existed in for modification
        // so must read and ignore this list
        if (version < 4 && retVal.Item1 != -1)
        {
            int count = inAccessor.ReadInt32();
            inAccessor.Position += count * sizeof(int);

            count = inAccessor.ReadInt32();
            HashSet<int> bundles = new(count);
            for (int i = 0; i < count; i++)
            {
                int hash = inAccessor.ReadInt32();
                bundles.UnionWith(s_bundleMapping[hash]);
            }
            retVal.Item7 = bundles;
            retVal.Item8 = bundles.Count > 0;
        }

        // as of version 4, only bundles the asset will be added to are stored, existing bundles
        // are extracted from the asset manager during the apply process
        else if (version > 3)
        {
            int count = inAccessor.ReadInt32();
            HashSet<int> bundles = new(count);
            for (int i = 0; i < count; i++)
            {
                int hash = inAccessor.ReadInt32();
                bundles.UnionWith(s_bundleMapping[hash]);
            }
            retVal.Item7 = bundles;
            retVal.Item8 = bundles.Count > 0;
        }

        return retVal;
    }

    private static BaseModResource.ResourceFlags FixChunk(int inResourceIndex, bool inHasBundlesToAdd, Guid inId,
        ref uint logicalOffset, ref uint logicalSize, ref uint rangeStart, ref uint rangeEnd, ref int firstMip,
        out IEnumerable<int> superBundlesToAdd)
    {
        if (firstMip == -1 && rangeEnd != 0)
        {
            // set the firstMip to 0 and hope not too many issues arise
            firstMip = 0;
        }

        if (firstMip <= 0 && logicalOffset != 0)
        {

        }

        ChunkAssetEntry? entry;
        BaseModResource.ResourceFlags flags = 0;
        superBundlesToAdd = Enumerable.Empty<int>();
        if ((entry = AssetManager.GetChunkAssetEntry(inId)) is null)
        {
            flags = BaseModResource.ResourceFlags.IsAdded;

            if (!inHasBundlesToAdd || firstMip != -1)
            {
                HashSet<int> temp = new();
                SuperBundleInfo? superBundleInfo = null;
                foreach (SuperBundleInfo sb in FileSystemManager.EnumerateSuperBundles())
                {
                    if (sb.Name.Contains("chunks", StringComparison.OrdinalIgnoreCase))
                    {
                        superBundleInfo = sb;
                    }
                }

                superBundleInfo ??= FileSystemManager.GetSuperBundle($"{FileSystemManager.GamePlatform}/globals");

                foreach (SuperBundleInstallChunk sbIc in superBundleInfo.InstallChunks)
                {
                    temp.Add(sbIc.Id);
                }

                Debug.Assert(temp.Count > 0);
                superBundlesToAdd = temp;
            }
        }
        else if (inResourceIndex == -1)
        {
            logicalOffset = entry.LogicalOffset;
            logicalSize = entry.LogicalSize;

            if (firstMip != -1 && rangeEnd == 0)
            {
                // we need to calculate the range in case the old mod didnt have it calculated for assets only added to bundles
                using (BlockAccessor accessor = new(AssetManager.GetRawAsset(entry)))
                {
                    long uncompressedSize = entry.LogicalOffset + entry.LogicalSize;
                    long uncompressedBundledSize = (entry.LogicalOffset & 0xFFFF) | entry.LogicalSize;
                    long sizeLeft = uncompressedSize - uncompressedBundledSize;
                    uint size = 0;

                    while (true)
                    {
                        ulong packed = accessor.ReadUInt64(Endian.Big);

                        int decompressedSize = (int)((packed >> 32) & 0x00FFFFFF);
                        CompressionType compressionType = (CompressionType)(packed >> 24);
                        Debug.Assert(((packed >> 20) & 0xF) == 7, "Invalid cas data");
                        int bufferSize = (int)(packed & 0x000FFFFF);

                        sizeLeft -= decompressedSize;
                        if (sizeLeft < 0)
                        {
                            break;
                        }

                        if ((compressionType & ~CompressionType.Obfuscated) == CompressionType.None)
                        {
                            bufferSize = decompressedSize;
                        }

                        size += (uint)(bufferSize + 8);
                        accessor.Position += bufferSize;
                    }

                    rangeStart = size;
                    rangeEnd = (uint)accessor.Length;
                }
            }
        }

        return flags;
    }

    private static int ReadArchive(List<Block<byte>> data, Dictionary<int, BlockAccessor> archiveStreams,
        DbObjectDict inDict, string inModName)
    {
        int archiveIndex = inDict.AsInt("archiveIndex", -1);
        if (archiveIndex == -1)
        {
            return -1;
        }

        if (!archiveStreams.TryGetValue(archiveIndex, out BlockAccessor? accessor))
        {
            string path = $"{inModName}_{archiveIndex:D2}.archive";
            if (!File.Exists(path))
            {
                return -1;
            }
            accessor = BlockAccessor.FromFile(path, false);
        }

        uint archiveOffset = inDict.AsUInt("archiveOffset");
        accessor.Position = archiveOffset;
        Block<byte> block = Block<byte>.CreateUninitialized(inDict.AsInt("compressedSize"));
        accessor.ReadExactly(block);

        data.Add(block);

        return data.Count - 1;
    }
}