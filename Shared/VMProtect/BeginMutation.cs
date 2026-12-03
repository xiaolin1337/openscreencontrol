using System;

namespace VMProtect;

[AttributeUsage(AttributeTargets.Constructor | AttributeTargets.Method)]
public sealed class BeginMutation : Attribute
{
}
