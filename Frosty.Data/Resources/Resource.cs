using System;

using Frosty.Toolkit.IO;

namespace Frosty.Data.Resources;

public abstract class Resource
{
    public abstract void Deserialize(DataAccessor inAccessor, ReadOnlySpan<byte> inResMeta);

    public abstract void Serialize(DataAccessor inAccessor, Span<byte> resMeta);
}