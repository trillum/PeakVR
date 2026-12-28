using System;
using System.Collections.Generic;
using System.Linq;
using PeakVR.Tests;

// Runs every test, or only the groups named on the command line, and fails if any of them did.
var groups = new Dictionary<string, Action<Tester>>
{
    ["arms"] = ArmTests.Run,
    ["walking"] = WalkTests.Run,
    ["weight"] = WeightTests.Run,
    ["hands"] = HandTests.Run,
    ["patches"] = PatchTests.Run
};

string[] unknown = args.Where(a => !groups.ContainsKey(a)).ToArray();
if (unknown.Length > 0)
{
    Console.WriteLine($"No such tests: {string.Join(", ", unknown)}. There are: {string.Join(", ", groups.Keys)}");
    return 2;
}

var tester = new Tester();
foreach ((string name, Action<Tester> run) in groups)
{
    if (args.Length > 0 && !args.Contains(name))
        continue;
    Console.WriteLine($"\n{name}");
    run(tester);
}

Console.WriteLine($"\n{tester.Passed} passed, {tester.Failed} failed");
return tester.Failed == 0 ? 0 : 1;

namespace PeakVR.Tests
{
    public sealed class Tester
    {
        public int Passed { get; private set; }
        public int Failed { get; private set; }

        /// <param name="measured">What came out, which is worth seeing even when it's fine.</param>
        public void Check(string what, bool ok, string measured = "")
        {
            if (ok)
                Passed++;
            else
                Failed++;
            Console.WriteLine($"  {(ok ? "ok  " : "FAIL")}  {what}{(measured == "" ? "" : $": {measured}")}");
        }
    }
}
