using System;
using System.Linq;
using DomainCentric.BuildingBlocks.Ddd.Tactical;
using Xunit;

namespace DomainCentric.ArchRules.Tests;

/// <summary>The combinators: evaluated in memory, and walked by an adapter into a query.</summary>
public sealed class SpecificationCombinatorsTests
{
    private sealed record Book(string Genre, int Pages);

    private sealed record InGenre(string Genre) : ISpecification<Book>
    {
        public bool IsSatisfiedBy(Book candidate) => candidate.Genre == Genre;
    }

    private sealed record LongerThan(int Pages) : ISpecification<Book>
    {
        public bool IsSatisfiedBy(Book candidate) => candidate.Pages > Pages;
    }

    private sealed record Unmapped : ISpecification<Book>
    {
        public bool IsSatisfiedBy(Book candidate) => true;
    }

    /// <summary>What an outgoing adapter does: composites generically, each leaf by its own mapping.</summary>
    private static string ToWhere(ISpecification<Book> spec) => spec switch
    {
        AndSpecification<Book> s => $"({ToWhere(s.Left)} AND {ToWhere(s.Right)})",
        OrSpecification<Book> s => $"({ToWhere(s.Left)} OR {ToWhere(s.Right)})",
        NotSpecification<Book> s => $"NOT {ToWhere(s.Negated)}",
        AllOfSpecification<Book> s => s.Operands.Count == 0 ? "TRUE" : "(" + string.Join(" AND ", s.Operands.Select(ToWhere)) + ")",
        AnyOfSpecification<Book> s => s.Operands.Count == 0 ? "FALSE" : "(" + string.Join(" OR ", s.Operands.Select(ToWhere)) + ")",
        InGenre s => $"genre = '{s.Genre}'",
        LongerThan s => $"pages > {s.Pages}",
        _ => throw new ArgumentException($"no query for {spec.GetType().Name}"),
    };

    private readonly Book _shortNovel = new("novel", 120);
    private readonly Book _longNovel = new("novel", 800);
    private readonly Book _longEssay = new("essay", 500);

    [Fact]
    public void AndOrNotEvaluateInMemory()
    {
        var novel = new InGenre("novel");
        var isLong = new LongerThan(300);
        Assert.True(novel.And(isLong).IsSatisfiedBy(_longNovel));
        Assert.False(novel.And(isLong).IsSatisfiedBy(_shortNovel));
        Assert.True(novel.Or(isLong).IsSatisfiedBy(_longEssay));
        Assert.True(isLong.Not().IsSatisfiedBy(_shortNovel));
    }

    [Fact]
    public void AllOfAndAnyOfEvaluateInMemory()
    {
        var all = Specifications.AllOf<Book>(new InGenre("novel"), new LongerThan(300));
        var any = Specifications.AnyOf<Book>(new InGenre("essay"), new LongerThan(700));
        Assert.True(all.IsSatisfiedBy(_longNovel));
        Assert.False(all.IsSatisfiedBy(_longEssay));
        Assert.True(any.IsSatisfiedBy(_longNovel));
        Assert.False(any.IsSatisfiedBy(_shortNovel));
        Assert.True(Specifications.AllOf<Book>().IsSatisfiedBy(_shortNovel));
        Assert.False(Specifications.AnyOf<Book>().IsSatisfiedBy(_shortNovel));
    }

    [Fact]
    public void AnAdapterWalksTheTreeIntoAQuery()
    {
        var spec = new InGenre("novel")
            .And(new LongerThan(300).Not())
            .Or(Specifications.AnyOf<Book>(new InGenre("essay"), new InGenre("poem")));
        Assert.Equal(
            "((genre = 'novel' AND NOT pages > 300) OR (genre = 'essay' OR genre = 'poem'))",
            ToWhere(spec));
        Assert.IsAssignableFrom<ICompositeSpecification<Book>>(spec);
    }

    [Fact]
    public void AnAdapterRefusesALeafItCannotTranslate() =>
        Assert.Throws<ArgumentException>(() => ToWhere(new InGenre("novel").And(new Unmapped())));

    [Fact]
    public void CombinatorsAreValues()
    {
        Assert.Equal(
            new AndSpecification<Book>(new InGenre("novel"), new LongerThan(3)),
            new InGenre("novel").And(new LongerThan(3)));
        Assert.Throws<ArgumentNullException>(() => new InGenre("novel").And(null!));
    }
}
