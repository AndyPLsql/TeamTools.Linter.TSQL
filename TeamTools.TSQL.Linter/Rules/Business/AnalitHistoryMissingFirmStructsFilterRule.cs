using Microsoft.SqlServer.TransactSql.ScriptDom;
using System;
using System.Collections.Generic;
using TeamTools.Common.Linting;

namespace TeamTools.TSQL.Linter.Rules
{
    /// <summary>
    /// Ensures that dbo.AnalitHistory is filtered by both IDFirm and IDStructs.
    /// </summary>
    [RuleIdentity("BS0006", "ANALITHISTORY_REQUIRES_IDFIRM_IDSTRUCTS")]
    internal sealed class AnalitHistoryMissingFirmStructsFilterRule : AbstractRule
    {
        private const string TargetTableName = "AnalitHistory";
        private const string TargetSchemaName = "dbo";
        private const string IdFirmColumnName = "IDFirm";
        private const string IdStructsColumnName = "IDStructs";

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

                var aliasesWithFirm = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var aliasesWithStructs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var hasUnqualifiedFirm = false;
                var hasUnqualifiedStructs = false;

                CollectColumnsFromWhere(node.WhereClause, aliasesWithFirm, aliasesWithStructs, ref hasUnqualifiedFirm, ref hasUnqualifiedStructs);
                CollectColumnsFromJoins(node.FromClause, aliasesWithFirm, aliasesWithStructs, ref hasUnqualifiedFirm, ref hasUnqualifiedStructs);

                for (var i = 0; i < targetAliases.Count; i++)
                {
                    var aliasInfo = targetAliases[i];
                    var hasFirm = aliasesWithFirm.Contains(aliasInfo.Alias) || CanUseUnqualified(targetAliases, hasUnqualifiedFirm, sourceCount);
                    var hasStructs = aliasesWithStructs.Contains(aliasInfo.Alias) || CanUseUnqualified(targetAliases, hasUnqualifiedStructs, sourceCount);

                    if (!hasFirm || !hasStructs)
                    {
                        callback(aliasInfo.Fragment, aliasInfo.Alias);
                    }
                }
            }

            private static bool CanUseUnqualified(List<TargetAliasInfo> targetAliases, bool hasUnqualified, int sourceCount)
            {
                return hasUnqualified && targetAliases.Count == 1 && sourceCount == 1;
            }

            private static void CollectColumnsFromWhere(
                WhereClause where,
                HashSet<string> aliasesWithFirm,
                HashSet<string> aliasesWithStructs,
                ref bool hasUnqualifiedFirm,
                ref bool hasUnqualifiedStructs)
            {
                if (where?.SearchCondition == null)
                {
                    return;
                }

                var visitor = new FirmStructsUsageVisitor(aliasesWithFirm, aliasesWithStructs);
                where.SearchCondition.Accept(visitor);
                hasUnqualifiedFirm |= visitor.HasUnqualifiedFirm;
                hasUnqualifiedStructs |= visitor.HasUnqualifiedStructs;
            }

            private static void CollectColumnsFromJoins(
                FromClause fromClause,
                HashSet<string> aliasesWithFirm,
                HashSet<string> aliasesWithStructs,
                ref bool hasUnqualifiedFirm,
                ref bool hasUnqualifiedStructs)
            {
                if (fromClause == null)
                {
                    return;
                }

                for (var i = 0; i < fromClause.TableReferences.Count; i++)
                {
                    CollectColumnsFromJoin(fromClause.TableReferences[i], aliasesWithFirm, aliasesWithStructs, ref hasUnqualifiedFirm, ref hasUnqualifiedStructs);
                }
            }

            private static void CollectColumnsFromJoin(
                TableReference tableRef,
                HashSet<string> aliasesWithFirm,
                HashSet<string> aliasesWithStructs,
                ref bool hasUnqualifiedFirm,
                ref bool hasUnqualifiedStructs)
            {
                if (tableRef == null)
                {
                    return;
                }

                if (tableRef is JoinParenthesisTableReference jp)
                {
                    CollectColumnsFromJoin(jp.Join, aliasesWithFirm, aliasesWithStructs, ref hasUnqualifiedFirm, ref hasUnqualifiedStructs);
                    return;
                }

                if (tableRef is QualifiedJoin qj)
                {
                    if (qj.SearchCondition != null)
                    {
                        var visitor = new FirmStructsUsageVisitor(aliasesWithFirm, aliasesWithStructs);
                        qj.SearchCondition.Accept(visitor);
                        hasUnqualifiedFirm |= visitor.HasUnqualifiedFirm;
                        hasUnqualifiedStructs |= visitor.HasUnqualifiedStructs;
                    }

                    CollectColumnsFromJoin(qj.FirstTableReference, aliasesWithFirm, aliasesWithStructs, ref hasUnqualifiedFirm, ref hasUnqualifiedStructs);
                    CollectColumnsFromJoin(qj.SecondTableReference, aliasesWithFirm, aliasesWithStructs, ref hasUnqualifiedFirm, ref hasUnqualifiedStructs);
                    return;
                }

                if (tableRef is JoinTableReference jt)
                {
                    CollectColumnsFromJoin(jt.FirstTableReference, aliasesWithFirm, aliasesWithStructs, ref hasUnqualifiedFirm, ref hasUnqualifiedStructs);
                    CollectColumnsFromJoin(jt.SecondTableReference, aliasesWithFirm, aliasesWithStructs, ref hasUnqualifiedFirm, ref hasUnqualifiedStructs);
                }
            }

            private static int GetSourceCount(FromClause fromClause)
            {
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

                if (tableRef is JoinParenthesisTableReference jp)
                {
                    return GetSourceCount(jp.Join);
                }

                if (tableRef is JoinTableReference jt)
                {
                    return GetSourceCount(jt.FirstTableReference) + GetSourceCount(jt.SecondTableReference);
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

                if (tableRef is JoinParenthesisTableReference jp)
                {
                    Collect(jp.Join, result);
                    return;
                }

                if (tableRef is JoinTableReference jt)
                {
                    Collect(jt.FirstTableReference, result);
                    Collect(jt.SecondTableReference, result);
                    return;
                }

                if (tableRef is NamedTableReference nt && IsTargetTable(nt))
                {
                    var alias = nt.Alias?.Value;
                    if (string.IsNullOrWhiteSpace(alias))
                    {
                        var ids = nt.SchemaObject.Identifiers;
                        alias = ids[ids.Count - 1].Value;
                    }

                    result.Add(new TargetAliasInfo(alias, nt));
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
        }

        private sealed class FirmStructsUsageVisitor : TSqlFragmentVisitor
        {
            private readonly HashSet<string> aliasesWithFirm;
            private readonly HashSet<string> aliasesWithStructs;

            public FirmStructsUsageVisitor(HashSet<string> aliasesWithFirm, HashSet<string> aliasesWithStructs)
            {
                this.aliasesWithFirm = aliasesWithFirm;
                this.aliasesWithStructs = aliasesWithStructs;
            }

            public bool HasUnqualifiedFirm { get; private set; }

            public bool HasUnqualifiedStructs { get; private set; }

            public override void ExplicitVisit(BooleanComparisonExpression node)
            {
                AddUsage(node?.FirstExpression);
                AddUsage(node?.SecondExpression);
            }

            private void AddUsage(ScalarExpression expression)
            {
                if (!(expression is ColumnReferenceExpression columnRef)
                    || columnRef.MultiPartIdentifier?.Identifiers == null
                    || columnRef.MultiPartIdentifier.Identifiers.Count == 0)
                {
                    return;
                }

                var ids = columnRef.MultiPartIdentifier.Identifiers;
                var columnName = ids[ids.Count - 1].Value;
                var isFirm = string.Equals(columnName, IdFirmColumnName, StringComparison.OrdinalIgnoreCase);
                var isStructs = string.Equals(columnName, IdStructsColumnName, StringComparison.OrdinalIgnoreCase);
                if (!isFirm && !isStructs)
                {
                    return;
                }

                if (ids.Count == 1)
                {
                    if (isFirm)
                    {
                        HasUnqualifiedFirm = true;
                    }

                    if (isStructs)
                    {
                        HasUnqualifiedStructs = true;
                    }

                    return;
                }

                var alias = ids[ids.Count - 2].Value;
                if (string.IsNullOrWhiteSpace(alias))
                {
                    return;
                }

                if (isFirm)
                {
                    aliasesWithFirm.Add(alias);
                }

                if (isStructs)
                {
                    aliasesWithStructs.Add(alias);
                }
            }
        }
    }
}
