using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Runtime.CompilerServices;

using Frosty.Sdk.Attributes;
using Frosty.Sdk.Ebx;
using Frosty.Sdk.Interfaces;
using Frosty.Sdk.Profiles;
using Frosty.Sdk.TypeSdk;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Emit;

namespace Frosty.Sdk.Tests.TypeSdk;

internal sealed class TypeSdkTests
{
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
    
    [Test]
    public void MemberInfoExtensions_ReadDirectAndArrayAttributes()
    {
        Type elementType = typeof(SampleArrayElement);
        Type arrayType = typeof(ObservableCollection<SampleArrayElement>);
        Type unattributedArrayType = typeof(ObservableCollection<SampleBase>);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(elementType.GetName(), Is.EqualTo("SampleElement"));
            Assert.That(elementType.GetGuid(), Is.EqualTo(Guid.Parse("11111111-2222-3333-4444-555555555555")));
            Assert.That(elementType.GetNameHash(), Is.EqualTo(0x11223344u));
            Assert.That(elementType.GetSignature(), Is.EqualTo(0xAABBCCDDu));

            Assert.That(arrayType.GetName(), Is.EqualTo("SampleElement-Array"));
            Assert.That(arrayType.GetGuid(), Is.EqualTo(Guid.Parse("66666666-7777-8888-9999-AAAAAAAAAAAA")));
            Assert.That(arrayType.GetNameHash(), Is.EqualTo(0x55667788u));
            Assert.That(arrayType.GetSignature(), Is.EqualTo(0x12345678u));

            Assert.That(unattributedArrayType.GetName(), Is.EqualTo("SampleBase-Array"));
            Assert.That(unattributedArrayType.GetGuid(), Is.EqualTo(Guid.Empty));
            Assert.That(unattributedArrayType.GetNameHash(), Is.EqualTo(uint.MaxValue));
            Assert.That(unattributedArrayType.GetSignature(), Is.EqualTo(uint.MaxValue));
        }
    }

    [Test]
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

        using (Assert.EnterMultipleScope())
        {
            Assert.That(derivedType.IsSubclassOf(baseType), Is.True);
            Assert.That(baseType.IsSubclassOf(baseType), Is.False);
            Assert.That(derivedType.IsSubclassOf(directAsset), Is.False);
            Assert.That(baseType.Flags, Is.EqualTo(new TypeFlags(TypeFlags.TypeEnum.Class, TypeFlags.CategoryEnum.Class)));
            Assert.That(metaType.Flags, Is.EqualTo(new TypeFlags(TypeFlags.TypeEnum.Struct, TypeFlags.CategoryEnum.Struct)));
            Assert.That(arrayType.Flags, Is.EqualTo(new TypeFlags(TypeFlags.TypeEnum.Array)));

            Assert.That(directAsset.Name, Is.EqualTo("TypeSdkTests_DirectTypeInfoAsset"));
            Assert.That(directAsset.NameHash, Is.EqualTo(0xEAD1CE2Bu));
            Assert.That(directAsset.Signature, Is.EqualTo(uint.MaxValue));
            Assert.That(directAsset.Type, Is.Null);

            Assert.That(resolved, Is.TypeOf<TypeInfoAsset>());
            TypeInfoAsset asset = (TypeInfoAsset)resolved!;
            Assert.That(asset.Name, Is.EqualTo(rawAsset.TypeName));
            Assert.That(asset.NameHash, Is.EqualTo(rawAsset.TypeNameHash));
            Assert.That(asset.Guid, Is.EqualTo(registeredGuid));
            Assert.That(asset.Flags, Is.Default);
            Assert.That(asset.IsSubclassOf(baseType), Is.False);
            Assert.That(asset.IsSubclassOf(asset), Is.False);
            Assert.That(asset.Type, Is.Null);

            Assert.That(TypeLibrary.GetType(registeredName), Is.SameAs(asset));
            Assert.That(TypeLibrary.GetType(registeredHash), Is.SameAs(asset));

            Assert.That(TypeLibrary.IsSameOrSubclassOf(asset, registeredName), Is.True);
            Assert.That(TypeLibrary.IsSameOrSubclassOf(registeredName, registeredName), Is.True);
            Assert.That(TypeLibrary.IsSameOrSubclassOf(asset, "TypeSdkTests_MissingType"), Is.False);
            Assert.That(TypeLibrary.IsSameOrSubclassOf("TypeSdkTests_MissingType", registeredName), Is.False);
        }
    }
}
