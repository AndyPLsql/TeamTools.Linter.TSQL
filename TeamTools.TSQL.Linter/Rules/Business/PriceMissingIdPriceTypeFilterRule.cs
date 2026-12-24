using TeamTools.Common.Linting;

namespace TeamTools.TSQL.Linter.Rules
{
    /// <summary>
    /// Ensures that dbo.t_Price is filtered by IDPriceType.
    /// </summary>
    [RuleIdentity("BS0002", "PRICE_REQUIRES_IDPRICETYPE")]
    internal sealed class PriceMissingIdPriceTypeFilterRule : RequiredColumnFilterRuleBase
    {
        protected override string TargetTableName => "t_Price";

        protected override string RequiredFilterColumnName => "IDPriceType";
    }
}
