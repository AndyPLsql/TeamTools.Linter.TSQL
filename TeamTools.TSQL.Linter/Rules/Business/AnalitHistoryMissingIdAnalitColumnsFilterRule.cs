using TeamTools.Common.Linting;

namespace TeamTools.TSQL.Linter.Rules
{
    /// <summary>
    /// Ensures that dbo.AnalitHistory is filtered by IDAnalitColumns.
    /// </summary>
    [RuleIdentity("BS0004", "ANALITHISTORY_REQUIRES_IDANALITCOLUMNS")]
    internal sealed class AnalitHistoryMissingIdAnalitColumnsFilterRule : RequiredColumnFilterRuleBase
    {
        protected override string TargetTableName => "AnalitHistory";

        protected override string RequiredFilterColumnName => "IDAnalitColumns";
    }
}
