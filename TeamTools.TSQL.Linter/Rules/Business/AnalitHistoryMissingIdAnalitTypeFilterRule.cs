using TeamTools.Common.Linting;

namespace TeamTools.TSQL.Linter.Rules
{
    /// <summary>
    /// Ensures that dbo.AnalitHistory is filtered by IDAnalitType.
    /// </summary>
    [RuleIdentity("BS0003", "ANALITHISTORY_REQUIRES_IDANALITTYPE")]
    internal sealed class AnalitHistoryMissingIdAnalitTypeFilterRule : RequiredColumnFilterRuleBase
    {
        protected override string TargetTableName => "AnalitHistory";

        protected override string RequiredFilterColumnName => "IDAnalitType";
    }
}
