using TeamTools.Common.Linting;

namespace TeamTools.TSQL.Linter.Rules
{
    /// <summary>
    /// Ensures that dbo.Analit is filtered by IDAnalitType.
    /// </summary>
    [RuleIdentity("BS0001", "ANALIT_REQUIRES_IDANALITTYPE")]
    internal sealed class AnalitMissingIdAnalitTypeFilterRule : RequiredColumnFilterRuleBase
    {
        protected override string TargetTableName => "Analit";

        protected override string RequiredFilterColumnName => "IDAnalitType";
    }
}
