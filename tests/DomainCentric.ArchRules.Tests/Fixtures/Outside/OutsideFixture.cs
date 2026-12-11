// Outside fixture - DCA-ONI-005: a domain that reaches files, the environment, the system clock, processes, the
// network and the console, the shared kernel's included; and one handed its instant and its clock.
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using DomainCentric.BuildingBlocks.Ddd.Strategic.Relationships;

namespace DomainCentric.ArchRules.Tests.Fixtures.Outside.Bad.Ledger.Domain
{
    /// <summary>Starts a process, writes to the console and asks the network; a URI is a value and passes.</summary>
    public class Audit
    {
        public void Record(string entry)
        {
            Process.Start("logger", entry);
            Console.WriteLine(entry + Dns.GetHostName());
        }

        public bool SameSource(Uri one, Uri other) => one == other;
    }

    /// <summary>Asks the environment and the system clock, once in a lambda.</summary>
    public class Ledger
    {
        public string? Region() => Environment.GetEnvironmentVariable("LEDGER_REGION");

        public long Stamp() => DateTime.Now.Ticks + Stopwatch.GetTimestamp();

        public Func<DateTime> Later() => () => DateTime.UtcNow;
    }

    /// <summary>Reads its own file.</summary>
    public class Statement
    {
        public string Text(string path) =>
            path.Length == 0 ? throw new FileNotFoundException(path) : File.ReadAllText(path);
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.Outside.Bad.SharedKernel
{
    [SharedKernel(Description = "Shared value objects")]
    public static class SharedKernelContext
    {
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.Outside.Bad.SharedKernel.Domain
{
    /// <summary>Reads the system clock: the shared kernel's domain is selected too.</summary>
    public sealed record Period(DateTimeOffset Start, DateTimeOffset End)
    {
        public bool IsOver() => DateTimeOffset.UtcNow > End;
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.Outside.Good.Ledger.Domain
{
    /// <summary>
    /// Takes the instant and its source as values; in-memory readers and streams reach nothing outside, and a URI is a
    /// value.
    /// </summary>
    public sealed record Posting(string Account, int Amount, DateTimeOffset At, Uri Source)
    {
        public DateOnly Day() => DateOnly.FromDateTime(At.UtcDateTime);

        public StringReader Memo() => new(Account);

        public MemoryStream Bytes() => new(System.Text.Encoding.UTF8.GetBytes(Account));

        public string Copy(TextReader from) => from.ReadToEnd();
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.Outside.Good.Ledger.Application
{
    using DomainCentric.ArchRules.Tests.Fixtures.Outside.Good.Ledger.Domain;

    /// <summary>Reads the clock outside the domain and hands the instant in.</summary>
    public class RecordPostingUseCase
    {
        public Posting Execute(string account, int amount, Uri source) => new(account, amount, DateTimeOffset.UtcNow, source);
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.Outside.Good.SharedKernel
{
    [SharedKernel(Description = "Shared value objects")]
    public static class SharedKernelContext
    {
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.Outside.Good.SharedKernel.Domain
{
    /// <summary>Reads the clock it is handed, never the system's.</summary>
    public sealed record Period(DateTimeOffset Start, DateTimeOffset End)
    {
        public bool IsOver(TimeProvider clock) => clock.GetUtcNow() > End;
    }
}
