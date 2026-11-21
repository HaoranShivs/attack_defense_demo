using System;
using FixedDuel.Tests;

internal static class Program
{
    private static int Main()
    {
        int passed = 0, failed = 0;
        foreach (var test in RegressionSuite.Cases())
        {
            try { test.Run(); passed++; Console.WriteLine("PASS " + test.Name); }
            catch (Exception ex) { failed++; Console.WriteLine("FAIL " + test.Name + "\n" + ex); }
        }
        Console.WriteLine($"Core checks: {passed} passed, {failed} failed.");
        return failed == 0 ? 0 : 1;
    }
}

