using Frosty.Data.Ebx;

namespace Frosty.Data.Interfaces;

/// <summary>
///     An instance in an EBX partition, implemented by the generated SDK classes.
/// </summary>
public interface IEbxInstance
{
    /// <summary>
    ///     Gets or sets the GUID of the instance in its partition.
    /// </summary>
    AssetClassGuid InstanceGuid { get; set; }
}