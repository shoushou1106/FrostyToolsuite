using Frosty.Data.DbObjects;
using Frosty.Data.Utils;
using Frosty.Toolkit.IO;

namespace Frosty.Data.Tests.DbObjects;

/// <summary>
///     Tests for the binary <see cref="DbObject" /> format.
/// </summary>
[TestClass]
public sealed class DbObjectTests
{
    private static byte[] ToBytes(DbObject value)
    {
        using MemoryStream stream = new();
        using DataAccessor accessor = new(stream, true);
        DbObject.Serialize(accessor, value);
        return stream.ToArray();
    }

    private static DbObject? FromBytes(byte[] data)
    {
        using DataAccessor accessor = new(new MemoryStream(data));
        return DbObject.Deserialize(accessor);
    }

    /// <summary>
    ///     Verify the byte layout.
    /// </summary>
    [TestMethod]
    public void Serialize_WritesFrostbiteLayout()
    {
        DbObjectDict dict = DbObject.CreateDict();
        dict.Set("a", 1);

        byte[] expected =
        [
            0x82, // Anonymous Dict
            0x08, // Size of the children and the terminator
            0x08, (byte)'a', 0x00, 0x01, 0x00, 0x00, 0x00, // Int "a" = 1
            0x00 // Terminator
        ];

        Assert.AreSequenceEqual(expected, ToBytes(dict));
    }

    /// <summary>
    ///     Verify that every value type, nested in dicts and lists, keeps its name and value through a round trip.
    /// </summary>
    [TestMethod]
    public void Deserialize_RoundTripsEveryType()
    {
        Guid guid = Guid.NewGuid();
        Sha1 sha1 = Sha1.HashData([1, 2, 3]);
        byte[] blob = [0xFF, 0x00];

        DbObjectDict root = DbObject.CreateDict();
        root.Set("bool", true);
        root.Set("string", "Größe");
        root.Set("int", -2);
        root.Set("long", long.MinValue);
        root.Set("float", 1.5f);
        root.Set("double", -2.25);
        root.Set("guid", guid);
        root.Set("sha1", sha1);
        root.Set("blob", blob);

        DbObjectList list = DbObject.CreateList("list");
        list.Add(7u);
        DbObjectDict inner = DbObject.CreateDict("inner");
        inner.Set("x", ulong.MaxValue);
        root.Set("inner", inner);
        list.Add(DbObject.CreateDict());
        root.Set("list", list);

        DbObjectDict result = FromBytes(ToBytes(root))!.AsDict();

        Assert.IsTrue(result.AsBoolean("bool"));
        Assert.AreEqual("Größe", result.AsString("string"));
        Assert.AreEqual(-2, result.AsInt("int"));
        Assert.AreEqual(long.MinValue, result.AsLong("long"));
        Assert.AreEqual(1.5f, result.AsFloat("float"));
        Assert.AreEqual(-2.25, result.AsDouble("double"));
        Assert.AreEqual(guid, result.AsGuid("guid"));
        Assert.AreEqual(sha1, result.AsSha1("sha1"));
        Assert.AreSequenceEqual(blob, result.AsBlob("blob"));
        Assert.AreEqual(ulong.MaxValue, result.AsDict("inner").AsULong("x"));
        Assert.HasCount(2, result.AsList("list"));
        Assert.AreEqual(7u, result.AsList("list")[0].AsUInt());
        Assert.IsTrue(result.AsList("list")[1].IsDict());
    }

    [TestMethod]
    public void Dict_KeysIgnoreCase()
    {
        DbObjectDict dict = DbObject.CreateDict();
        dict.Set("superBundles", DbObject.CreateList("superBundles"));

        Assert.IsNotNull(dict.AsList("superbundles", null));
    }

    [TestMethod]
    public void Set_RejectsValueNamedDifferently()
    {
        DbObjectDict dict = DbObject.CreateDict();

        Assert.ThrowsExactly<ArgumentException>(() => dict.Set("meta", DbObject.CreateDict()));
        Assert.ThrowsExactly<ArgumentException>(() => dict.Set("meta", DbObject.CreateList("other")));
    }
}