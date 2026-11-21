using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace FixedDuel.Tests
{
    public sealed class CombatRegressionTests
    {
        public static IEnumerable<TestCaseData> Cases()
        {
            foreach (var test in RegressionSuite.Cases()) yield return new TestCaseData(test.Run).SetName(test.Name);
        }
        [TestCaseSource(nameof(Cases))]
        public void RunRegression(Action test) => test();
    }
}

