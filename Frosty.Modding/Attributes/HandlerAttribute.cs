using System;

namespace Frosty.Modding.Attributes;

public class HandlerAttribute : Attribute
{
    public int Hash { get; }

    public HandlerAttribute(int inHash)
    {
        Hash = inHash;
    }

    public HandlerAttribute(string inName)
    {
        Hash = Data.Utils.Fnv1.HashString(inName, true);
    }
}