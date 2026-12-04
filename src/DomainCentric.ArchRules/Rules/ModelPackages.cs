using System;
using System.Collections.Generic;
using System.Linq;
using ArchUnitNET.Domain;

namespace DomainCentric.ArchRules.Rules;

/// <summary>
/// The cut of a domain-model namespace: the model namespace of a context (<c>&lt;domain layer
/// namespace&gt;.&lt;Model&gt;</c>), the sub-namespace directly below it a type sits in, and which of those
/// sub-namespaces are aggregate namespaces - the ones that hold an aggregate root. A sub-namespace without an
/// aggregate root is a concept module.
/// </summary>
internal sealed class ModelPackages
{
    private readonly DcaArchitecture _arch;
    private readonly HashSet<string> _aggregatePackages;

    public ModelPackages(DcaArchitecture arch, Func<IType, bool> isAggregateRoot)
    {
        _arch = arch;
        _aggregatePackages = arch.Types
            .Where(isAggregateRoot)
            .Select(SubPackage)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The model namespace of the type's context, when the type sits in the domain model.</summary>
    public string? ModelPackage(IType type) =>
        _arch.InDomainModel(type) && _arch.PlacementOf(type) is { Layer: DcaLayout.Layer.Domain } placement
            ? placement.LayerNamespace + "." + _arch.Layout.ModelSegment
            : null;

    /// <summary>
    /// The model namespace of the domain layer the type sits in, whether or not the type sits inside the model
    /// namespace itself - for a type the domain layer holds beside its model.
    /// </summary>
    public string? ModelPackageOfLayer(IType type) =>
        _arch.PlacementOf(type) is { Layer: DcaLayout.Layer.Domain } placement
            ? placement.LayerNamespace + "." + _arch.Layout.ModelSegment
            : null;

    /// <summary>Whether the type sits directly in its model namespace.</summary>
    public bool InModelPackageItself(IType type) =>
        ModelPackage(type) is { } model && model == Namespace(type);

    /// <summary>The sub-namespace directly below the model namespace the type sits in, at any depth below.</summary>
    public string? SubPackage(IType type)
    {
        if (ModelPackage(type) is not { } model || !Namespace(type).StartsWith(model + ".", StringComparison.Ordinal))
        {
            return null;
        }

        var rest = Namespace(type).Substring(model.Length + 1);
        var dot = rest.IndexOf('.');
        return model + "." + (dot < 0 ? rest : rest.Substring(0, dot));
    }

    /// <summary>The aggregate namespace the type sits in, if its sub-namespace holds an aggregate root.</summary>
    public string? AggregatePackage(IType type) =>
        SubPackage(type) is { } sub && _aggregatePackages.Contains(sub) ? sub : null;

    private static string Namespace(IType type) => type.Namespace?.FullName ?? "";
}
