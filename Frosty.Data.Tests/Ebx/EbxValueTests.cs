using Frosty.Data.Ebx;
using Frosty.Data.Interfaces;
using Frosty.Data.TypeSdk;

namespace Frosty.Data.Tests.Ebx;

/// <summary>
///     Tests for the equality of the EBX value types and the instance lists of <see cref="EbxPartition" />.
/// </summary>
[TestClass]
public sealed class EbxValueTests
{
    /// <summary>
    ///     Verify that two boxed values are equal when the values are equal, not only when they are the same object.
    /// </summary>
    [TestMethod]
    public void BoxedValueRef_ComparesValues()
    {
        TypeFlags flags = new(TypeFlags.TypeEnum.Int32);
        BoxedValueRef a = new(42, flags);
        BoxedValueRef b = new(42, flags);

        Assert.AreEqual(a, b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.AreNotEqual(new BoxedValueRef(43, flags), a);
        Assert.AreNotEqual(new BoxedValueRef(42, new TypeFlags(TypeFlags.TypeEnum.UInt32)), a);
    }

    /// <summary>
    ///     Verify that an ID only equals another ID, so <see cref="object.Equals(object)" /> is symmetric.
    /// </summary>
    [TestMethod]
    public void AssetClassGuid_EqualsOnlyAssetClassGuid()
    {
        Guid guid = Guid.NewGuid();
        AssetClassGuid exported = new(guid, 3);
        object boxedGuid = guid;
        object boxedId = 3;

        Assert.AreEqual(new AssetClassGuid(guid, 3), exported);
        Assert.IsFalse(exported.Equals(boxedGuid));
        Assert.IsFalse(exported.Equals(boxedId));
        Assert.IsFalse(new AssetClassGuid(3).IsExported);
    }

    /// <summary>
    ///     Verify that every added instance has a reference count, so <see cref="EbxPartition.RootInstances" /> works.
    /// </summary>
    [TestMethod]
    public void EbxPartition_CountsReferencesOfAddedInstances()
    {
        TestInstance primary = new();
        TestInstance second = new();
        EbxPartition partition = new(primary, second);

        TestInstance added = new() { InstanceGuid = new AssetClassGuid(Guid.Empty, -1) };
        partition.AddObject(added);

        Assert.AreSequenceEqual<IEbxInstance>([primary, second, added], partition.RootInstances);
        Assert.AreEqual(2, added.InstanceGuid.InternalId);
        Assert.AreSame(second, partition.GetObject(second.InstanceGuid.ExportedGuid));
        Assert.IsNull(partition.GetObject(Guid.NewGuid()));
    }

    /// <summary>
    ///     Verify that removing an instance also removes its reference count, so <see cref="EbxPartition.RootInstances" />
    ///     works.
    /// </summary>
    [TestMethod]
    public void EbxPartition_RemovesReferenceCountWithInstance()
    {
        TestInstance primary = new();
        TestInstance second = new();
        TestInstance third = new();
        EbxPartition partition = new(primary, second, third);

        Assert.IsTrue(partition.RemoveObject(second));
        Assert.IsFalse(partition.RemoveObject(second));
        Assert.AreSequenceEqual<IEbxInstance>([primary, third], partition.RootInstances);
    }

    private sealed class TestInstance : IEbxInstance
    {
        public AssetClassGuid InstanceGuid { get; set; }
    }
}