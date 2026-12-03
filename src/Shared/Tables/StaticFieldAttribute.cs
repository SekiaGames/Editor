using System;

namespace ET
{
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public class StaticFieldAttribute: Attribute
    {
    }
}
