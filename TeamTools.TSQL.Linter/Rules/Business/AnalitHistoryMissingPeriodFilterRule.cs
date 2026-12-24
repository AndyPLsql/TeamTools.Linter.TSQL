using Microsoft.SqlServer.TransactSql.ScriptDom;
using System;
using System.Collections.Generic;
using TeamTools.Common.Linting;

namespace TeamTools.TSQL.Linter.Rules
{
    /// <summary>
    /// Ensures that dbo.AnalitHistory is filtered by DateFrom and DateTo.
    /// </summary>
    [RuleIdentity("BS0007", "ANALITHISTORY_REQUIRES_PERIOD")]
    internal sealed class AnalitHistoryMissingPeriodFilterRule : AbstractRule
    {
        private const string TargetTableName = "AnalitHistory";
        private const string TargetSchemaName = "dbo";
        private const string DateFromColumnName = "DateFrom";
        private const string DateToColumnName = "DateTo";

        protected override void ValidateBatch(TSqlBatch node)
        {
            node.AcceptChildren(new QueryValidator(ViolationHandlerWithMessage));
        }

        private sealed class QueryValidator : TSqlFragmentVisitor
        {
            private readonly Action<TSqlFragment, string> callback;
            private readonly HashSet<QuerySpecification> analyzedQueries = new HashSet<QuerySpecification>();

            public QueryValidator(Action<TSqlFragment, string> callback)
            {
                this.callback = callback;
            }

            public override void Visit(QuerySpecification node)
            {
                AnalyzeQuery(node);
            }

            private static bool CanUseUnqualifiedColumn(
                List<TargetAliasInfo> targetAliases,
                bool hasUnqualifiedColumn,
                int sourceCount)
            {
                return hasUnqualifiedColumn && targetAliases.Count == 1 && sourceCount == 1;
            }

            private void AnalyzeQuery(QuerySpecification node)
            {
                if (node == null || analyzedQueries.Contains(node))
                {
                    return;
                }

                analyzedQueries.Add(node);
                if (node.FromClause == null)
                {
                    return;
                }

                var sourceCount = GetSourceCount(node.FromClause);
                var targetAliases = new TargetAliasCollector().GetAliases(node.FromClause);
                if (targetAliases.Count == 0)
                {
                    return;
                }

                var aliasesWithDateFrom = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var aliasesWithDateFromComparison = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var aliasesWithDateTo = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var aliasesWithDateToNonNull = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var aliasesWithDateToNull = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var aliasesWithDateToNotNull = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var aliasesWithMinMaxDateFrom = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                var hasUnqualifiedDateFrom = false;
                var hasUnqualifiedDateFromComparison = false;
                var hasUnqualifiedDateTo = false;
                var hasUnqualifiedDateToNonNull = false;
                var hasUnqualifiedDateToNull = false;
                var hasUnqualifiedDateToNotNull = false;
                var hasUnqualifiedMinMaxDateFrom = false;

                CollectMinMaxDateFromFromSelect(node.SelectElements, aliasesWithMinMaxDateFrom, ref hasUnqualifiedMinMaxDateFrom);

                CollectColumnsFromWhere(
                    node.WhereClause,
                    aliasesWithDateFrom,
                    aliasesWithDateFromComparison,
                    aliasesWithDateTo,
                    aliasesWithDateToNonNull,
                    aliasesWithDateToNull,
                    aliasesWithDateToNotNull,
                    ref hasUnqualifiedDateFrom,
                    ref hasUnqualifiedDateFromComparison,
                    ref hasUnqualifiedDateTo,
                    ref hasUnqualifiedDateToNonNull,
                    ref hasUnqualifiedDateToNull,
                    ref hasUnqualifiedDateToNotNull);

                CollectColumnsFromJoins(
                    node.FromClause,
                    aliasesWithDateFrom,
                    aliasesWithDateFromComparison,
                    aliasesWithDateTo,
                    aliasesWithDateToNonNull,
                    aliasesWithDateToNull,
                    aliasesWithDateToNotNull,
                    ref hasUnqualifiedDateFrom,
                    ref hasUnqualifiedDateFromComparison,
                    ref hasUnqualifiedDateTo,
                    ref hasUnqualifiedDateToNonNull,
                    ref hasUnqualifiedDateToNull,
                    ref hasUnqualifiedDateToNotNull);

                for (var i = 0; i < targetAliases.Count; i++)
                {
                    var aliasInfo = targetAliases[i];

                    var hasMinMaxDateFrom = aliasesWithMinMaxDateFrom.Contains(aliasInfo.Alias)
                        || CanUseUnqualifiedColumn(targetAliases, hasUnqualifiedMinMaxDateFrom, sourceCount);

                    if (hasMinMaxDateFrom)
                    {
                        continue;
                    }

                    var hasDateFrom = aliasesWithDateFrom.Contains(aliasInfo.Alias)
                        || CanUseUnqualifiedColumn(targetAliases, hasUnqualifiedDateFrom, sourceCount);
                    var hasStrictDateFromComparison = aliasesWithDateFromComparison.Contains(aliasInfo.Alias)
                        || CanUseUnqualifiedColumn(targetAliases, hasUnqualifiedDateFromComparison, sourceCount);

                    var hasDateTo = aliasesWithDateTo.Contains(aliasInfo.Alias)
                        || CanUseUnqualifiedColumn(targetAliases, hasUnqualifiedDateTo, sourceCount);
                    var hasDateToNonNull = aliasesWithDateToNonNull.Contains(aliasInfo.Alias)
                        || CanUseUnqualifiedColumn(targetAliases, hasUnqualifiedDateToNonNull, sourceCount);

                    var hasDateToNull = aliasesWithDateToNull.Contains(aliasInfo.Alias)
                        || CanUseUnqualifiedColumn(targetAliases, hasUnqualifiedDateToNull, sourceCount);
                    var hasDateToNotNull = aliasesWithDateToNotNull.Contains(aliasInfo.Alias)
                        || CanUseUnqualifiedColumn(targetAliases, hasUnqualifiedDateToNotNull, sourceCount);

                    // Exclusive exception: only "DateTo IS NULL" is allowed by itself.
                    if (hasDateToNull && !hasDateToNonNull)
                    {
                        continue;
                    }

                    if (!hasDateFrom || (!hasDateTo && !hasStrictDateFromComparison))
                    {
                        callback(aliasInfo.Fragment, aliasInfo.Alias);
                    }
                }
            }

            private static void CollectMinMaxDateFromFromSelect(
                IList<SelectElement> selectElements,
                HashSet<string> aliasesWithMinMaxDateFrom,
                ref bool hasUnqualifiedMinMaxDateFrom)
            {
                if (selectElements == null)
                {
                    return;
                }

                for (var i = 0; i < selectElements.Count; i++)
                {
                    if (!(selectElements[i] is SelectScalarExpression scalar) || scalar.Expression == null)
                    {
                        continue;
                    }

                    var visitor = new MinMaxDateFromUsageVisitor(aliasesWithMinMaxDateFrom);
                    scalar.Expression.Accept(visitor);
                    hasUnqualifiedMinMaxDateFrom |= visitor.HasUnqualifiedMinMaxDateFrom;
                }
            }

            private static void CollectColumnsFromWhere(
                WhereClause whereClause,
                HashSet<string> aliasesWithDateFrom,
                HashSet<string> aliasesWithDateFromComparison,
                HashSet<string> aliasesWithDateTo,
                HashSet<string> aliasesWithDateToNonNull,
                HashSet<string> aliasesWithDateToNull,
                HashSet<string> aliasesWithDateToNotNull,
                ref bool hasUnqualifiedDateFrom,
                ref bool hasUnqualifiedDateFromComparison,
                ref bool hasUnqualifiedDateTo,
                ref bool hasUnqualifiedDateToNonNull,
                ref bool hasUnqualifiedDateToNull,
                ref bool hasUnqualifiedDateToNotNull)
            {
                if (whereClause?.SearchCondition == null)
                {
                    return;
                }

                var visitor = new PeriodColumnUsageVisitor(
                    aliasesWithDateFrom,
                    aliasesWithDateFromComparison,
                    aliasesWithDateTo,
                    aliasesWithDateToNonNull,
                    aliasesWithDateToNull,
                    aliasesWithDateToNotNull);
                whereClause.SearchCondition.Accept(visitor);

                hasUnqualifiedDateFrom |= visitor.HasUnqualifiedDateFrom;
                hasUnqualifiedDateFromComparison |= visitor.HasUnqualifiedDateFromComparison;
                hasUnqualifiedDateTo |= visitor.HasUnqualifiedDateTo;
                hasUnqualifiedDateToNonNull |= visitor.HasUnqualifiedDateToNonNull;
                hasUnqualifiedDateToNull |= visitor.HasUnqualifiedDateToNull;
                hasUnqualifiedDateToNotNull |= visitor.HasUnqualifiedDateToNotNull;
            }

            private static void CollectColumnsFromJoins(
                FromClause fromClause,
                HashSet<string> aliasesWithDateFrom,
                HashSet<string> aliasesWithDateFromComparison,
                HashSet<string> aliasesWithDateTo,
                HashSet<string> aliasesWithDateToNonNull,
                HashSet<string> aliasesWithDateToNull,
                HashSet<string> aliasesWithDateToNotNull,
                ref bool hasUnqualifiedDateFrom,
                ref bool hasUnqualifiedDateFromComparison,
                ref bool hasUnqualifiedDateTo,
                ref bool hasUnqualifiedDateToNonNull,
                ref bool hasUnqualifiedDateToNull,
                ref bool hasUnqualifiedDateToNotNull)
            {
                if (fromClause == null)
                {
                    return;
                }

                for (var i = 0; i < fromClause.TableReferences.Count; i++)
                {
                    CollectColumnsFromJoin(
                        fromClause.TableReferences[i],
                        aliasesWithDateFrom,
                        aliasesWithDateFromComparison,
                        aliasesWithDateTo,
                        aliasesWithDateToNonNull,
                        aliasesWithDateToNull,
                        aliasesWithDateToNotNull,
                        ref hasUnqualifiedDateFrom,
                        ref hasUnqualifiedDateFromComparison,
                        ref hasUnqualifiedDateTo,
                        ref hasUnqualifiedDateToNonNull,
                        ref hasUnqualifiedDateToNull,
                        ref hasUnqualifiedDateToNotNull);
                }
            }

            private static void CollectColumnsFromJoin(
                TableReference tableRef,
                HashSet<string> aliasesWithDateFrom,
                HashSet<string> aliasesWithDateFromComparison,
                HashSet<string> aliasesWithDateTo,
                HashSet<string> aliasesWithDateToNonNull,
                HashSet<string> aliasesWithDateToNull,
                HashSet<string> aliasesWithDateToNotNull,
                ref bool hasUnqualifiedDateFrom,
                ref bool hasUnqualifiedDateFromComparison,
                ref bool hasUnqualifiedDateTo,
                ref bool hasUnqualifiedDateToNonNull,
                ref bool hasUnqualifiedDateToNull,
                ref bool hasUnqualifiedDateToNotNull)
            {
                if (tableRef == null)
                {
                    return;
                }

                if (tableRef is JoinParenthesisTableReference joinParenthesis)
                {
                    CollectColumnsFromJoin(
                        joinParenthesis.Join,
                        aliasesWithDateFrom,
                        aliasesWithDateFromComparison,
                        aliasesWithDateTo,
                        aliasesWithDateToNonNull,
                        aliasesWithDateToNull,
                        aliasesWithDateToNotNull,
                        ref hasUnqualifiedDateFrom,
                        ref hasUnqualifiedDateFromComparison,
                        ref hasUnqualifiedDateTo,
                        ref hasUnqualifiedDateToNonNull,
                        ref hasUnqualifiedDateToNull,
                        ref hasUnqualifiedDateToNotNull);
                    return;
                }

                if (tableRef is QualifiedJoin qualifiedJoin)
                {
                    if (qualifiedJoin.SearchCondition != null)
                    {
                        var visitor = new PeriodColumnUsageVisitor(
                            aliasesWithDateFrom,
                            aliasesWithDateFromComparison,
                            aliasesWithDateTo,
                            aliasesWithDateToNonNull,
                            aliasesWithDateToNull,
                            aliasesWithDateToNotNull);
                        qualifiedJoin.SearchCondition.Accept(visitor);

                        hasUnqualifiedDateFrom |= visitor.HasUnqualifiedDateFrom;
                        hasUnqualifiedDateFromComparison |= visitor.HasUnqualifiedDateFromComparison;
                        hasUnqualifiedDateTo |= visitor.HasUnqualifiedDateTo;
                        hasUnqualifiedDateToNonNull |= visitor.HasUnqualifiedDateToNonNull;
                        hasUnqualifiedDateToNull |= visitor.HasUnqualifiedDateToNull;
                        hasUnqualifiedDateToNotNull |= visitor.HasUnqualifiedDateToNotNull;
                    }

                    CollectColumnsFromJoin(
                        qualifiedJoin.FirstTableReference,
                        aliasesWithDateFrom,
                        aliasesWithDateFromComparison,
                        aliasesWithDateTo,
                        aliasesWithDateToNonNull,
                        aliasesWithDateToNull,
                        aliasesWithDateToNotNull,
                        ref hasUnqualifiedDateFrom,
                        ref hasUnqualifiedDateFromComparison,
                        ref hasUnqualifiedDateTo,
                        ref hasUnqualifiedDateToNonNull,
                        ref hasUnqualifiedDateToNull,
                        ref hasUnqualifiedDateToNotNull);

                    CollectColumnsFromJoin(
                        qualifiedJoin.SecondTableReference,
                        aliasesWithDateFrom,
                        aliasesWithDateFromComparison,
                        aliasesWithDateTo,
                        aliasesWithDateToNonNull,
                        aliasesWithDateToNull,
                        aliasesWithDateToNotNull,
                        ref hasUnqualifiedDateFrom,
                        ref hasUnqualifiedDateFromComparison,
                        ref hasUnqualifiedDateTo,
                        ref hasUnqualifiedDateToNonNull,
                        ref hasUnqualifiedDateToNull,
                        ref hasUnqualifiedDateToNotNull);
                    return;
                }

                if (tableRef is JoinTableReference joinTableReference)
                {
                    CollectColumnsFromJoin(
                        joinTableReference.FirstTableReference,
                        aliasesWithDateFrom,
                        aliasesWithDateFromComparison,
                        aliasesWithDateTo,
                        aliasesWithDateToNonNull,
                        aliasesWithDateToNull,
                        aliasesWithDateToNotNull,
                        ref hasUnqualifiedDateFrom,
                        ref hasUnqualifiedDateFromComparison,
                        ref hasUnqualifiedDateTo,
                        ref hasUnqualifiedDateToNonNull,
                        ref hasUnqualifiedDateToNull,
                        ref hasUnqualifiedDateToNotNull);

                    CollectColumnsFromJoin(
                        joinTableReference.SecondTableReference,
                        aliasesWithDateFrom,
                        aliasesWithDateFromComparison,
                        aliasesWithDateTo,
                        aliasesWithDateToNonNull,
                        aliasesWithDateToNull,
                        aliasesWithDateToNotNull,
                        ref hasUnqualifiedDateFrom,
                        ref hasUnqualifiedDateFromComparison,
                        ref hasUnqualifiedDateTo,
                        ref hasUnqualifiedDateToNonNull,
                        ref hasUnqualifiedDateToNull,
                        ref hasUnqualifiedDateToNotNull);
                }
            }

            private static int GetSourceCount(FromClause fromClause)
            {
                if (fromClause == null)
                {
                    return 0;
                }

                var count = 0;
                for (var i = 0; i < fromClause.TableReferences.Count; i++)
                {
                    count += GetSourceCount(fromClause.TableReferences[i]);
                }

                return count;
            }

            private static int GetSourceCount(TableReference tableRef)
            {
                if (tableRef == null)
                {
                    return 0;
                }

                if (tableRef is JoinParenthesisTableReference joinParenthesis)
                {
                    return GetSourceCount(joinParenthesis.Join);
                }

                if (tableRef is JoinTableReference joinTableReference)
                {
                    return GetSourceCount(joinTableReference.FirstTableReference)
                        + GetSourceCount(joinTableReference.SecondTableReference);
                }

                return 1;
            }
        }

        private sealed class TargetAliasInfo
        {
            public TargetAliasInfo(string alias, TSqlFragment fragment)
            {
                Alias = alias;
                Fragment = fragment;
            }

            public string Alias { get; }

            public TSqlFragment Fragment { get; }
        }

        private sealed class TargetAliasCollector
        {
            public List<TargetAliasInfo> GetAliases(FromClause fromClause)
            {
                var result = new List<TargetAliasInfo>();
                if (fromClause == null)
                {
                    return result;
                }

                for (var i = 0; i < fromClause.TableReferences.Count; i++)
                {
                    Collect(fromClause.TableReferences[i], result);
                }

                return result;
            }

            private static void Collect(TableReference tableRef, List<TargetAliasInfo> result)
            {
                if (tableRef == null)
                {
                    return;
                }

                if (tableRef is JoinParenthesisTableReference joinParenthesis)
                {
                    Collect(joinParenthesis.Join, result);
                    return;
                }

                if (tableRef is JoinTableReference joinTableReference)
                {
                    Collect(joinTableReference.FirstTableReference, result);
                    Collect(joinTableReference.SecondTableReference, result);
                    return;
                }

                if (tableRef is NamedTableReference namedTableReference && IsTargetTable(namedTableReference))
                {
                    var alias = GetAliasOrTableName(namedTableReference);
                    result.Add(new TargetAliasInfo(alias, namedTableReference));
                }
            }

            private static bool IsTargetTable(NamedTableReference node)
            {
                if (node?.SchemaObject?.Identifiers == null || node.SchemaObject.Identifiers.Count == 0)
                {
                    return false;
                }

                var ids = node.SchemaObject.Identifiers;
                if (ids.Count == 1)
                {
                    return string.Equals(ids[0].Value, TargetTableName, StringComparison.OrdinalIgnoreCase);
                }

                var schema = ids[ids.Count - 2].Value;
                var table = ids[ids.Count - 1].Value;
                return string.Equals(schema, TargetSchemaName, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(table, TargetTableName, StringComparison.OrdinalIgnoreCase);
            }

            private static string GetAliasOrTableName(NamedTableReference node)
            {
                if (node.Alias != null && !string.IsNullOrWhiteSpace(node.Alias.Value))
                {
                    return node.Alias.Value;
                }

                var ids = node.SchemaObject.Identifiers;
                return ids[ids.Count - 1].Value;
            }
        }

        private sealed class PeriodColumnUsageVisitor : TSqlFragmentVisitor
        {
            private readonly HashSet<string> aliasesWithDateFrom;
            private readonly HashSet<string> aliasesWithDateFromComparison;
            private readonly HashSet<string> aliasesWithDateTo;
            private readonly HashSet<string> aliasesWithDateToNonNull;
            private readonly HashSet<string> aliasesWithDateToNull;
            private readonly HashSet<string> aliasesWithDateToNotNull;

            public PeriodColumnUsageVisitor(
                HashSet<string> aliasesWithDateFrom,
                HashSet<string> aliasesWithDateFromComparison,
                HashSet<string> aliasesWithDateTo,
                HashSet<string> aliasesWithDateToNonNull,
                HashSet<string> aliasesWithDateToNull,
                HashSet<string> aliasesWithDateToNotNull)
            {
                this.aliasesWithDateFrom = aliasesWithDateFrom;
                this.aliasesWithDateFromComparison = aliasesWithDateFromComparison;
                this.aliasesWithDateTo = aliasesWithDateTo;
                this.aliasesWithDateToNonNull = aliasesWithDateToNonNull;
                this.aliasesWithDateToNull = aliasesWithDateToNull;
                this.aliasesWithDateToNotNull = aliasesWithDateToNotNull;
            }

            public bool HasUnqualifiedDateFrom { get; private set; }
            public bool HasUnqualifiedDateFromComparison { get; private set; }

            public bool HasUnqualifiedDateTo { get; private set; }
            public bool HasUnqualifiedDateToNonNull { get; private set; }

            public bool HasUnqualifiedDateToNull { get; private set; }
            public bool HasUnqualifiedDateToNotNull { get; private set; }

            public override void ExplicitVisit(BooleanComparisonExpression node)
            {
                var markAsComparison = node?.ComparisonType == BooleanComparisonType.Equals;
                AddComparedColumnUsage(node?.FirstExpression, markAsComparison);
                AddComparedColumnUsage(node?.SecondExpression, markAsComparison);
                base.ExplicitVisit(node);
            }

            public override void ExplicitVisit(ColumnReferenceExpression node)
            {
                AddColumnUsage(node, markAsComparison: false);
            }

            public override void ExplicitVisit(BooleanIsNullExpression node)
            {
                AddDateToNullabilityUsage(node);
            }

            private void AddDateToNullabilityUsage(BooleanIsNullExpression node)
            {
                var expression = node?.Expression;
                if (!(expression is ColumnReferenceExpression columnRef)
                    || columnRef.MultiPartIdentifier?.Identifiers == null
                    || columnRef.MultiPartIdentifier.Identifiers.Count == 0)
                {
                    return;
                }

                var ids = columnRef.MultiPartIdentifier.Identifiers;
                var columnName = ids[ids.Count - 1].Value;
                if (!string.Equals(columnName, DateToColumnName, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                var isNotNullCheck = node?.IsNot == true;
                if (ids.Count == 1)
                {
                    if (isNotNullCheck)
                    {
                        HasUnqualifiedDateToNotNull = true;
                    }
                    else
                    {
                        HasUnqualifiedDateToNull = true;
                    }

                    return;
                }

                var aliasName = ids[ids.Count - 2].Value;
                if (string.IsNullOrWhiteSpace(aliasName))
                {
                    return;
                }

                if (isNotNullCheck)
                {
                    aliasesWithDateToNotNull.Add(aliasName);
                }
                else
                {
                    aliasesWithDateToNull.Add(aliasName);
                }
            }

            private void AddComparedColumnUsage(ScalarExpression expression, bool markAsComparison)
            {
                if (!(expression is ColumnReferenceExpression columnRef))
                {
                    return;
                }

                AddColumnUsage(columnRef, markAsComparison);
            }

            private void AddColumnUsage(ColumnReferenceExpression columnRef, bool markAsComparison)
            {
                if (columnRef?.MultiPartIdentifier?.Identifiers == null
                    || columnRef.MultiPartIdentifier.Identifiers.Count == 0)
                {
                    return;
                }

                var ids = columnRef.MultiPartIdentifier.Identifiers;
                var columnName = ids[ids.Count - 1].Value;

                var isDateFrom = string.Equals(columnName, DateFromColumnName, StringComparison.OrdinalIgnoreCase);
                var isDateTo = string.Equals(columnName, DateToColumnName, StringComparison.OrdinalIgnoreCase);
                if (!isDateFrom && !isDateTo)
                {
                    return;
                }

                if (ids.Count == 1)
                {
                    if (isDateFrom)
                    {
                        HasUnqualifiedDateFrom = true;
                        if (markAsComparison)
                        {
                            HasUnqualifiedDateFromComparison = true;
                        }
                    }

                    if (isDateTo)
                    {
                        HasUnqualifiedDateTo = true;
                        HasUnqualifiedDateToNonNull = true;
                    }

                    return;
                }

                var aliasName = ids[ids.Count - 2].Value;
                if (string.IsNullOrWhiteSpace(aliasName))
                {
                    return;
                }

                if (isDateFrom)
                {
                    aliasesWithDateFrom.Add(aliasName);
                    if (markAsComparison)
                    {
                        aliasesWithDateFromComparison.Add(aliasName);
                    }
                }

                if (isDateTo)
                {
                    aliasesWithDateTo.Add(aliasName);
                    aliasesWithDateToNonNull.Add(aliasName);
                }
            }
        }

        private sealed class MinMaxDateFromUsageVisitor : TSqlFragmentVisitor
        {
            private readonly HashSet<string> aliasesWithMinMaxDateFrom;

            public MinMaxDateFromUsageVisitor(HashSet<string> aliasesWithMinMaxDateFrom)
            {
                this.aliasesWithMinMaxDateFrom = aliasesWithMinMaxDateFrom;
            }

            public bool HasUnqualifiedMinMaxDateFrom { get; private set; }

            public override void ExplicitVisit(FunctionCall node)
            {
                if (node == null
                    || node.FunctionName == null
                    || node.Parameters == null
                    || node.Parameters.Count != 1)
                {
                    return;
                }

                var fn = node.FunctionName.Value;
                var isMin = string.Equals(fn, "MIN", StringComparison.OrdinalIgnoreCase);
                var isMax = string.Equals(fn, "MAX", StringComparison.OrdinalIgnoreCase);
                if (!isMin && !isMax)
                {
                    return;
                }

                if (!(node.Parameters[0] is ColumnReferenceExpression columnRef)
                    || columnRef.MultiPartIdentifier?.Identifiers == null
                    || columnRef.MultiPartIdentifier.Identifiers.Count == 0)
                {
                    return;
                }

                var ids = columnRef.MultiPartIdentifier.Identifiers;
                var columnName = ids[ids.Count - 1].Value;
                if (!string.Equals(columnName, DateFromColumnName, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                if (ids.Count == 1)
                {
                    HasUnqualifiedMinMaxDateFrom = true;
                    return;
                }

                var aliasName = ids[ids.Count - 2].Value;
                if (!string.IsNullOrWhiteSpace(aliasName))
                {
                    aliasesWithMinMaxDateFrom.Add(aliasName);
                }
            }
        }
    }
}
