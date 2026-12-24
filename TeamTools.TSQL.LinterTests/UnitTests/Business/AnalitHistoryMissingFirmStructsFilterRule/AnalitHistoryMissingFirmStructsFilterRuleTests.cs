using NUnit.Framework;
using System.Collections.Generic;
using TeamTools.TSQL.Linter.Rules;

namespace TeamTools.TSQL.LinterTests
{
    [Category("Linter.TSQL.Business")]
    [TestOfRule(typeof(AnalitHistoryMissingFirmStructsFilterRule))]
    public sealed class AnalitHistoryMissingFirmStructsFilterRuleTests : BaseRuleTest
    {
        [TestCaseSource(nameof(TestCasePresets))]
        public override void TestRule(string scriptPath, int expectedViolationCount)
        {
            CheckRuleViolations(scriptPath, expectedViolationCount);
        }

        private static IEnumerable<object> TestCasePresets()
        {
            return GetTestSources(typeof(AnalitHistoryMissingFirmStructsFilterRuleTests));
        }
    }
}
