using System.Collections.ObjectModel;

using Frosty.Data.Attributes;
using Frosty.Data.Interfaces;
using Frosty.Data.TypeSdk;

namespace Frosty.Data.Tests.TypeSdk;

[TestClass]
public sealed class TypeSdkTests
{
    [TestMethod]
    public void MemberInfoExtensions_ReadDirectAndArrayAttributes()
    {
        Type elementType = typeof(SampleArrayElement);
        Type arrayType = typeof(ObservableCollection<SampleArrayElement>);
        Type unattributedArrayType = typeof(ObservableCollection<SampleBase>);

        Assert.AreEqual("SampleElement", elementType.GetName());
        Assert.AreEqual(Guid.Parse("11111111-2222-3333-4444-555555555555"), elementType.GetGuid());
        Assert.AreEqual(0x11223344u, elementType.GetNameHash());
        Assert.AreEqual(0xAABBCCDDu, elementType.GetSignature());

        Assert.AreEqual("SampleElement-Array", arrayType.GetName());
        Assert.AreEqual(Guid.Parse("66666666-7777-8888-9999-AAAAAAAAAAAA"), arrayType.GetGuid());
        Assert.AreEqual(0x55667788u, arrayType.GetNameHash());
        Assert.AreEqual(0x12345678u, arrayType.GetSignature());

        Assert.AreEqual("SampleBase-Array", unattributedArrayType.GetName());
        Assert.AreEqual(Guid.Empty, unattributedArrayType.GetGuid());
        Assert.AreEqual(uint.MaxValue, unattributedArrayType.GetNameHash());
        Assert.AreEqual(uint.MaxValue, unattributedArrayType.GetSignature());
    }

    [TestMethod]
    public void SdkTypeAndTypeInfoAsset_BehaveCorrectly()
    {
        SdkType baseType = new(typeof(SampleBase));
        SdkType derivedType = new(typeof(SampleDerived));
        SdkType metaType = new(typeof(SampleArrayElement));
        SdkType arrayType = new(typeof(ObservableCollection<SampleArrayElement>));

        TypeInfoAsset directAsset = new(
            "TypeSdkTests_DirectTypeInfoAsset",
            0xEAD1CE2Bu,
            Guid.Parse("88888888-9999-AAAA-BBBB-CCCCCCCCCCCC"));

        Guid registeredGuid = Guid.Parse("77777777-8888-9999-AAAA-BBBBBBBBBBBB");
        const string registeredName = "TypeSdkTests_RegisteredTypeInfoAsset";
        const uint registeredHash = 0xDEADBEEFu;
        SampleRawTypeInfoAsset rawAsset = new(registeredName, registeredHash);
        TypeLibrary.AddTypeInfoAsset(registeredGuid, rawAsset);
        IFrostbiteType? resolved = TypeLibrary.GetType(registeredGuid);

        Assert.IsTrue(derivedType.IsSubclassOf(baseType));
        Assert.IsFalse(baseType.IsSubclassOf(baseType));
        Assert.IsFalse(derivedType.IsSubclassOf(directAsset));
        Assert.AreEqual(new TypeFlags(TypeFlags.TypeEnum.Class, TypeFlags.CategoryEnum.Class), baseType.Flags);
        Assert.AreEqual(new TypeFlags(TypeFlags.TypeEnum.Struct, TypeFlags.CategoryEnum.Struct), metaType.Flags);
        Assert.AreEqual(new TypeFlags(TypeFlags.TypeEnum.Array), arrayType.Flags);

        Assert.AreEqual("TypeSdkTests_DirectTypeInfoAsset", directAsset.Name);
        Assert.AreEqual(0xEAD1CE2Bu, directAsset.NameHash);
        Assert.AreEqual(uint.MaxValue, directAsset.Signature);
        Assert.IsNull(directAsset.Type);

        TypeInfoAsset asset = Assert.IsExactInstanceOfType<TypeInfoAsset>(resolved);
        Assert.AreEqual(rawAsset.TypeName, asset.Name);
        Assert.AreEqual(rawAsset.TypeNameHash, asset.NameHash);
        Assert.AreEqual(registeredGuid, asset.Guid);
        Assert.AreEqual(default, asset.Flags);
        Assert.IsFalse(asset.IsSubclassOf(baseType));
        Assert.IsFalse(asset.IsSubclassOf(asset));
        Assert.IsNull(asset.Type);

        Assert.AreSame(asset, TypeLibrary.GetType(registeredName));
        Assert.AreSame(asset, TypeLibrary.GetType(registeredHash));

        Assert.IsTrue(TypeLibrary.IsSameOrSubclassOf(asset, registeredName));
        Assert.IsTrue(TypeLibrary.IsSameOrSubclassOf(registeredName, registeredName));
        Assert.IsFalse(TypeLibrary.IsSameOrSubclassOf(asset, "TypeSdkTests_MissingType"));
        Assert.IsFalse(TypeLibrary.IsSameOrSubclassOf("TypeSdkTests_MissingType", registeredName));
    }

    [EbxTypeMeta(TypeFlags.TypeEnum.Struct, TypeFlags.CategoryEnum.Struct)]
    [DisplayName("SampleElement")]
    [Guid("11111111-2222-3333-4444-555555555555")]
    [NameHash(0x11223344u)]
    [Signature(0xAABBCCDDu)]
    [ArrayName("SampleElement-Array")]
    [ArrayGuid("66666666-7777-8888-9999-AAAAAAAAAAAA")]
    [ArrayHash(0x55667788u)]
    [ArraySignature(0x12345678u)]
    private sealed class SampleArrayElement;

    private class SampleBase;

    private sealed class SampleDerived : SampleBase;

    private sealed record SampleRawTypeInfoAsset(string TypeName, uint TypeNameHash);
}