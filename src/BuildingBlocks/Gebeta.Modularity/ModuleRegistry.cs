using System.Reflection;
using Gebeta.Application;

namespace Gebeta.Modularity;

/// <summary>The modules running in this host and who serves each capability.</summary>
public sealed class ModuleRegistry : IPermissionCatalogue
{
    internal ModuleRegistry(IReadOnlyList<IErpModule> modules, IReadOnlyList<CapabilityBinding> capabilities)
    {
        Modules = modules;
        Capabilities = capabilities;
        Permissions = modules.SelectMany(m => m.PermissionNames)
            .SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f is { IsLiteral: true, FieldType: var type } && type == typeof(string)))
            .Select(f => (string)f.GetRawConstantValue()!)
            .Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>Installed modules, in registration order (requirements first).</summary>
    public IReadOnlyList<IErpModule> Modules { get; }

    public IReadOnlyList<CapabilityBinding> Capabilities { get; }

    /// <summary>Every permission of the installed modules, in the order they are declared.</summary>
    public IReadOnlyList<string> Permissions { get; }

    public bool IsInstalled(string moduleId) =>
        Modules.Any(m => string.Equals(m.Info.Id, moduleId, StringComparison.OrdinalIgnoreCase));
}
