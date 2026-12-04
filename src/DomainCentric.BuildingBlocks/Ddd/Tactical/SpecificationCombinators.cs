using System;
using System.Collections.Generic;
using System.Linq;

namespace DomainCentric.BuildingBlocks.Ddd.Tactical;

/// <summary>
/// Composite specification: satisfied when both <c>Left</c> and <c>Right</c> are satisfied.
/// A generic combinator without domain meaning; build it with <see cref="Specifications.And{T}"/>.
/// </summary>
/// <typeparam name="T">The type of candidate the specification evaluates.</typeparam>
/// <param name="Left">The first operand.</param>
/// <param name="Right">The second operand.</param>
public sealed record AndSpecification<T>(ISpecification<T> Left, ISpecification<T> Right) : ICompositeSpecification<T>
{
    /// <summary>The first operand.</summary>
    public ISpecification<T> Left { get; } = Left ?? throw new ArgumentNullException(nameof(Left));

    /// <summary>The second operand.</summary>
    public ISpecification<T> Right { get; } = Right ?? throw new ArgumentNullException(nameof(Right));

    /// <inheritdoc />
    public bool IsSatisfiedBy(T candidate) => Left.IsSatisfiedBy(candidate) && Right.IsSatisfiedBy(candidate);
}

/// <summary>
/// Composite specification: satisfied when <c>Left</c> or <c>Right</c> is satisfied.
/// A generic combinator without domain meaning; build it with <see cref="Specifications.Or{T}"/>.
/// </summary>
/// <typeparam name="T">The type of candidate the specification evaluates.</typeparam>
/// <param name="Left">The first operand.</param>
/// <param name="Right">The second operand.</param>
public sealed record OrSpecification<T>(ISpecification<T> Left, ISpecification<T> Right) : ICompositeSpecification<T>
{
    /// <summary>The first operand.</summary>
    public ISpecification<T> Left { get; } = Left ?? throw new ArgumentNullException(nameof(Left));

    /// <summary>The second operand.</summary>
    public ISpecification<T> Right { get; } = Right ?? throw new ArgumentNullException(nameof(Right));

    /// <inheritdoc />
    public bool IsSatisfiedBy(T candidate) => Left.IsSatisfiedBy(candidate) || Right.IsSatisfiedBy(candidate);
}

/// <summary>
/// Composite specification: satisfied when <c>Negated</c> is not satisfied.
/// A generic combinator without domain meaning; build it with <see cref="Specifications.Not{T}"/>.
/// </summary>
/// <typeparam name="T">The type of candidate the specification evaluates.</typeparam>
/// <param name="Negated">The operand it negates.</param>
public sealed record NotSpecification<T>(ISpecification<T> Negated) : ICompositeSpecification<T>
{
    /// <summary>The operand it negates.</summary>
    public ISpecification<T> Negated { get; } = Negated ?? throw new ArgumentNullException(nameof(Negated));

    /// <inheritdoc />
    public bool IsSatisfiedBy(T candidate) => !Negated.IsSatisfiedBy(candidate);
}

/// <summary>
/// Composite specification: satisfied when every operand is satisfied — with none, always.
/// Build it with <see cref="Specifications.AllOf{T}"/>.
/// </summary>
/// <typeparam name="T">The type of candidate the specification evaluates.</typeparam>
public sealed record AllOfSpecification<T> : ICompositeSpecification<T>
{
    /// <summary>Creates the composite over a copy of <paramref name="operands"/>.</summary>
    /// <param name="operands">The operands, none of them null.</param>
    public AllOfSpecification(IEnumerable<ISpecification<T>> operands) =>
        Operands = Copy(operands);

    /// <summary>The operands, as given.</summary>
    public IReadOnlyList<ISpecification<T>> Operands { get; }

    /// <inheritdoc />
    public bool IsSatisfiedBy(T candidate) => Operands.All(operand => operand.IsSatisfiedBy(candidate));

    internal static IReadOnlyList<ISpecification<T>> Copy(IEnumerable<ISpecification<T>> operands)
    {
        var copy = (operands ?? throw new ArgumentNullException(nameof(operands))).ToList();
        if (copy.Any(operand => operand is null))
        {
            throw new ArgumentNullException(nameof(operands));
        }

        return copy.AsReadOnly();
    }
}

/// <summary>
/// Composite specification: satisfied when at least one operand is satisfied — with none, never.
/// Build it with <see cref="Specifications.AnyOf{T}"/>.
/// </summary>
/// <typeparam name="T">The type of candidate the specification evaluates.</typeparam>
public sealed record AnyOfSpecification<T> : ICompositeSpecification<T>
{
    /// <summary>Creates the composite over a copy of <paramref name="operands"/>.</summary>
    /// <param name="operands">The operands, none of them null.</param>
    public AnyOfSpecification(IEnumerable<ISpecification<T>> operands) =>
        Operands = AllOfSpecification<T>.Copy(operands);

    /// <summary>The operands, as given.</summary>
    public IReadOnlyList<ISpecification<T>> Operands { get; }

    /// <inheritdoc />
    public bool IsSatisfiedBy(T candidate) => Operands.Any(operand => operand.IsSatisfiedBy(candidate));
}

/// <summary>
/// The closed set of generic combinators over <see cref="ISpecification{T}"/>: <see cref="AndSpecification{T}"/>,
/// <see cref="OrSpecification{T}"/>, <see cref="NotSpecification{T}"/>, <see cref="AllOfSpecification{T}"/> and
/// <see cref="AnyOfSpecification{T}"/>. Each holds its operands as data, so an outgoing adapter can walk the tree and
/// translate it into a query; every other specification is a leaf the adapter maps by type. Implemented only here.
/// </summary>
/// <typeparam name="T">The type of candidate the specification evaluates.</typeparam>
public interface ICompositeSpecification<T> : ISpecification<T>
{
}

/// <summary>
/// The combinators of <see cref="ISpecification{T}"/>: <c>And</c>, <c>Or</c>, <c>Not</c>, <c>AllOf</c>, <c>AnyOf</c>.
/// Generic, without domain meaning and inspectable, so a domain model never declares its own. There is no
/// lambda-based factory: a leaf specification is a domain type whose state is values, so an adapter can map it.
/// </summary>
public static class Specifications
{
    /// <summary>A specification satisfied when <paramref name="left"/> and <paramref name="right"/> are both satisfied.</summary>
    /// <typeparam name="T">The candidate type.</typeparam>
    /// <param name="left">The first operand.</param>
    /// <param name="right">The second operand.</param>
    /// <returns>The composite specification.</returns>
    public static ISpecification<T> And<T>(this ISpecification<T> left, ISpecification<T> right) =>
        new AndSpecification<T>(left, right);

    /// <summary>A specification satisfied when <paramref name="left"/> or <paramref name="right"/> is satisfied.</summary>
    /// <typeparam name="T">The candidate type.</typeparam>
    /// <param name="left">The first operand.</param>
    /// <param name="right">The second operand.</param>
    /// <returns>The composite specification.</returns>
    public static ISpecification<T> Or<T>(this ISpecification<T> left, ISpecification<T> right) =>
        new OrSpecification<T>(left, right);

    /// <summary>A specification satisfied when <paramref name="specification"/> is not.</summary>
    /// <typeparam name="T">The candidate type.</typeparam>
    /// <param name="specification">The operand to negate.</param>
    /// <returns>The negated specification.</returns>
    public static ISpecification<T> Not<T>(this ISpecification<T> specification) =>
        new NotSpecification<T>(specification);

    /// <summary>A specification satisfied when every operand is satisfied; with none, always.</summary>
    /// <typeparam name="T">The candidate type.</typeparam>
    /// <param name="operands">The operands.</param>
    /// <returns>The composite specification.</returns>
    public static ISpecification<T> AllOf<T>(params ISpecification<T>[] operands) =>
        new AllOfSpecification<T>(operands);

    /// <summary>A specification satisfied when at least one operand is satisfied; with none, never.</summary>
    /// <typeparam name="T">The candidate type.</typeparam>
    /// <param name="operands">The operands.</param>
    /// <returns>The composite specification.</returns>
    public static ISpecification<T> AnyOf<T>(params ISpecification<T>[] operands) =>
        new AnyOfSpecification<T>(operands);
}
