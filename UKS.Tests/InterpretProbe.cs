using System;
using System.IO;
using BrainSimulator.Modules;
using Xunit;

namespace UKS.Tests;

/// <summary>
/// A probe for trying sentences by hand: INTERPRET_PROBE names a file of inputs, one per line; a blank line starts a fresh
/// interpreter; a line starting with "!" also prints the report for that input; "#" lines are comments. Each input and its
/// answer go to INTERPRET_PROBE_OUT (default: the input file + ".out"). Does nothing without INTERPRET_PROBE.
/// </summary>
public class InterpretProbe
{
    [Fact]
    public void Probe()
    {
        string? file = Environment.GetEnvironmentVariable("INTERPRET_PROBE");
        if (string.IsNullOrEmpty(file)) return;
        string outFile = Environment.GetEnvironmentVariable("INTERPRET_PROBE_OUT") ?? file + ".out";
        using var writer = new StreamWriter(outFile);
        ModuleInterpret? module = null;
        foreach (string raw in File.ReadAllLines(file))
        {
            string line = raw.Trim();
            if (line.StartsWith('#')) continue;
            if (line == "")
            {
                module = null;
                writer.WriteLine();
                continue;
            }
            bool report = line.StartsWith('!');
            if (report) line = line[1..].Trim();
            if (module is null)
            {
                var store = new UKS();
                store.CreateInitialStructure();
                module = new ModuleInterpret { theUKS = store };
                module.Initialize();
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            string details = module.NewInput(line, rememberUnknownWords: true);
            writer.WriteLine($"> {line}   ({clock.Elapsed.TotalSeconds:F1} s)");
            writer.WriteLine("  " + module.Answer.Replace("\n", "\n  "));
            if (report) writer.WriteLine(details);
            writer.Flush();
        }
    }
}
