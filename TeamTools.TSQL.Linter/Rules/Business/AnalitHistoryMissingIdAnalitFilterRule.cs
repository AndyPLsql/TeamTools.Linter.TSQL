using Microsoft.SqlServer.TransactSql.ScriptDom;
using System;
using System.Collections.Generic;
using TeamTools.Common.Linting;

namespace TeamTools.TSQL.Linter.Rules
{
    /// <summary>
            /// Ensures that AnalitHistory.IDAnalit is used in predicate
    /// when AnalitHistory is linked to Analit by IDAnalitType or by IDFirm+IDStructs.
    /// </summary>
    [RuleIdentity("BS0005", "ANALITHISTORY_REQUIRES_IDANALIT")]
    internal sealed class AnalitHistoryMissingIdAnalitFilterRule : AbstractRule
    {
        private const string AnalitHistoryTableName = "AnalitHistory";
        private const string AnalitTableName = "Analit";
        private const string DefaultSchemaName = "dbo";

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
                if (node == null || analyzedQueries.Contains(node) || node.FromClause == null)
                {
                    return;
                }

                analyzedQueries.Add(node);

                var aliasCollector = new AliasCollector();
                var aliases = aliasCollector.Collect(node.FromClause);
                if (aliases.AnalitHistoryAliases.Count == 0 || aliases.AnalitAliases.Count == 0)
                {
                    return;
                }

                var relationDetector = new RelationDetector(aliases.AnalitHistoryAliases, aliases.AnalitAliases);
                if (node.WhereClause?.SearchCondition != null)
                {
                    node.WhereClause.SearchCondition.Accept(relationDetector);
                }

                for (var i = 0; i < node.FromClause.TableReferences.Count; i++)
                {
                    CollectJoinConditions(node.FromClause.TableReferences[i], relationDetector);
                }

                foreach (var ah in aliases.AnalitHistoryAliases)
                {
                    var hasTriggeringRelation = relationDetector.HasTypeRelation(ah.Alias)
                        || relationDetector.HasFirmStructsRelation(ah.Alias);
                    if (!hasTriggeringRelation)
                    {
                        continue;
                    }

                    if (!relationDetector.HasIdAnalitUsage(ah.Alias))
                    {
                        callback(ah.Fragment, ah.Alias);
                    }
                }
            }

            private static void CollectJoinConditions(TableReference tableRef, RelationDetector detector)
            {
                if (tableRef == null)
                {
                    return;
                }

                if (tableRef is JoinParenthesisTableReference jp)
                {
                    CollectJoinConditions(jp.Join, detector);
                    return;
                }

                if (tableRef is QualifiedJoin qj)
                {
                    if (qj.SearchCondition != null)
                    {
                        qj.SearchCondition.Accept(detector);
                    }

                    CollectJoinConditions(qj.FirstTableReference, detector);
                    CollectJoinConditions(qj.SecondTableReference, detector);
                    return;
                }

                if (tableRef is JoinTableReference jt)
                {
                    CollectJoinConditions(jt.FirstTableReference, detector);
                    CollectJoinConditions(jt.SecondTableReference, detector);
                }
            }
        }

        private sealed class AliasInfo
        {
            public AliasInfo(string alias, TSqlFragment fragment)
            {
                Alias = alias;
                Fragment = fragment;
            }

            public string Alias { get; }

            public TSqlFragment Fragment { get; }
        }

        private sealed class AliasSets
        {
            public List<AliasInfo> AnalitHistoryAliases { get; } = new List<AliasInfo>();

            public HashSet<string> AnalitAliases { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        private sealed class AliasCollector
        {
            public AliasSets Collect(FromClause fromClause)
            {
                var result = new AliasSets();
                if (fromClause == null)
                {
                    return result;
                }

                for (var i = 0; i < fromClause.TableReferences.Count; i++)
                {
                    CollectFromTableReference(fromClause.TableReferences[i], result);
                }

                return result;
            }

            private static void CollectFromTableReference(TableReference tableRef, AliasSets result)
            {
                if (tableRef == null)
                {
                    return;
                }

                if (tableRef is JoinParenthesisTableReference jp)
                {
                    CollectFromTableReference(jp.Join, result);
                    return;
                }

                if (tableRef is JoinTableReference jt)
                {
                    CollectFromTableReference(jt.FirstTableReference, result);
                    CollectFromTableReference(jt.SecondTableReference, result);
                    return;
                }

                if (!(tableRef is NamedTableReference nt) || !TryGetTableName(nt, out var tableName))
                {
                    return;
                }

                var alias = nt.Alias?.Value;
                if (string.IsNullOrWhiteSpace(alias))
                {
                    var ids = nt.SchemaObject.Identifiers;
                    alias = ids[ids.Count - 1].Value;
                }

                if (string.Equals(tableName, AnalitHistoryTableName, StringComparison.OrdinalIgnoreCase))
                {
                    result.AnalitHistoryAliases.Add(new AliasInfo(alias, nt));
                }
                else if (string.Equals(tableName, AnalitTableName, StringComparison.OrdinalIgnoreCase))
                {
                    result.AnalitAliases.Add(alias);
                }
            }

            private static bool TryGetTableName(NamedTableReference node, out string tableName)
            {
                tableName = null;
                if (node?.SchemaObject?.Identifiers == null || node.SchemaObject.Identifiers.Count == 0)
                {
                    return false;
                }

                var ids = node.SchemaObject.Identifiers;
                if (ids.Count == 1)
                {
                    tableName = ids[0].Value;
                    return true;
                }

                var schema = ids[ids.Count - 2].Value;
                tableName = ids[ids.Count - 1].Value;
                return string.Equals(schema, DefaultSchemaName, StringComparison.OrdinalIgnoreCase);
            }
        }

        private sealed class RelationDetector : TSqlFragmentVisitor
        {
            private readonly HashSet<string> ahAliases;
            private readonly HashSet<string> analitAliases;

            private readonly HashSet<string> ahWithTypeRelation = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<string> ahWithFirmRelation = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<string> ahWithStructsRelation = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<string> ahWithIdAnalitUsage = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public RelationDetector(List<AliasInfo> ahAliases, HashSet<string> analitAliases)
            {
                this.ahAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < ahAliases.Count; i++)
                {
                    this.ahAliases.Add(ahAliases[i].Alias);
                }

                this.analitAliases = analitAliases;
            }

            public bool HasTypeRelation(string ahAlias) => ahWithTypeRelation.Contains(ahAlias);

            public bool HasFirmStructsRelation(string ahAlias) => ahWithFirmRelation.Contains(ahAlias) && ahWithStructsRelation.Contains(ahAlias);

            public bool HasIdAnalitUsage(string ahAlias) => ahWithIdAnalitUsage.Contains(ahAlias);

            public override void ExplicitVisit(BooleanComparisonExpression node)
            {
                if (node == null)
                {
                    return;
                }

                MarkIdAnalitUsage(node.FirstExpression);
                MarkIdAnalitUsage(node.SecondExpression);

                if (node.ComparisonType != BooleanComparisonType.Equals)
                {
                    return;
                }

                if (!TryGetAliasColumn(node.FirstExpression, out var leftAlias, out var leftColumn)
                    || !TryGetAliasColumn(node.SecondExpression, out var rightAlias, out var rightColumn))
                {
                    return;
                }

                if (IsAhToAnalit(leftAlias, rightAlias))
                {
                    Register(leftAlias, leftColumn, rightColumn);
                }
                else if (IsAhToAnalit(rightAlias, leftAlias))
                {
                    Register(rightAlias, rightColumn, leftColumn);
                }
            }

            private void Register(string ahAlias, string ahColumn, string analitColumn)
            {
                if (string.Equals(ahColumn, "IDAnalitType", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(analitColumn, "IDAnalitType", StringComparison.OrdinalIgnoreCase))
                {
                    ahWithTypeRelation.Add(ahAlias);
                }

                if (string.Equals(ahColumn, "IDFirm", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(analitColumn, "IDFirm", StringComparison.OrdinalIgnoreCase))
                {
                    ahWithFirmRelation.Add(ahAlias);
                }

                if (string.Equals(ahColumn, "IDStructs", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(analitColumn, "IDStructs", StringComparison.OrdinalIgnoreCase))
                {
                    ahWithStructsRelation.Add(ahAlias);
                }

                if (string.Equals(ahColumn, "IDAnalit", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(analitColumn, "IDAnalit", StringComparison.OrdinalIgnoreCase))
                {
                    ahWithIdAnalitUsage.Add(ahAlias);
                }
            }

            private void MarkIdAnalitUsage(ScalarExpression expression)
            {
                if (!TryGetAliasColumn(expression, out var alias, out var column))
                {
                    return;
                }

                if (ahAliases.Contains(alias)
                    && string.Equals(column, "IDAnalit", StringComparison.OrdinalIgnoreCase))
                {
                    ahWithIdAnalitUsage.Add(alias);
                }
            }

            private bool IsAhToAnalit(string firstAlias, string secondAlias)
            {
                return ahAliases.Contains(firstAlias) && analitAliases.Contains(secondAlias);
            }

            private static bool TryGetAliasColumn(ScalarExpression expression, out string alias, out string column)
            {
                alias = null;
                column = null;

                if (!(expression is ColumnReferenceExpression columnRef)
                    || columnRef.MultiPartIdentifier?.Identifiers == null)
                {
                    return false;
                }

                var ids = columnRef.MultiPartIdentifier.Identifiers;
                if (ids.Count < 2)
                {
                    return false;
                }

                alias = ids[ids.Count - 2].Value;
                column = ids[ids.Count - 1].Value;
                return !string.IsNullOrWhiteSpace(alias) && !string.IsNullOrWhiteSpace(column);
            }
        }
    }
}
