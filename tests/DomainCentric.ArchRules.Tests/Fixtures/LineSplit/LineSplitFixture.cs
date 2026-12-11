// LineSplit fixture - DCA-ONI-006: a domain that reads a document line by line, and one whose value object parses its
// own short notation.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace DomainCentric.ArchRules.Tests.Fixtures.LineSplit.Bad.Ledger.Domain
{
    /// <summary>Holds the document's text and reads it line by line.</summary>
    public class Journal
    {
        private readonly string _text;

        public Journal(string text) => _text = text;

        public string? First() => new StringReader(_text).ReadLine();

        public string[] All(string path) => File.ReadAllLines(path);

        public int Count()
        {
            var count = 0;
            foreach (var _ in _text.AsSpan().EnumerateLines())
            {
                count++;
            }

            return count;
        }

        public Task<string?> FirstLaterAsync() => Task.Run(() => new StringReader(_text).ReadLineAsync());

        public string? Typed() => Console.ReadLine();

        // Split's separator is not seen: not reported.
        public string[] Fields() => _text.Split('\t');
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.LineSplit.Good.Ledger.Domain
{
    /// <summary>A value object parsing its own short notation splits nothing into lines.</summary>
    public sealed record AccountCode(string Prefix, int Number)
    {
        public static AccountCode Parse(string code)
        {
            var parts = code.Split('-');
            return new AccountCode(parts[0], int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture));
        }
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.LineSplit.Good.Ledger.Application
{
    using DomainCentric.ArchRules.Tests.Fixtures.LineSplit.Good.Ledger.Domain;

    /// <summary>Outside the domain, splitting a document into lines is not selected.</summary>
    public class ImportPostingsUseCase
    {
        public List<AccountCode> Execute(string document)
        {
            var codes = new List<AccountCode>();
            using var reader = new StringReader(document);
            while (reader.ReadLine() is { } line)
            {
                codes.Add(AccountCode.Parse(line));
            }

            return codes;
        }
    }
}
