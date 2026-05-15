using Microsoft.SqlServer.TransactSql.ScriptDom;
using System;
using System.Collections.Generic;
using TeamTools.Common.Linting;

namespace TeamTools.TSQL.Linter.Rules
{
    /// <summary>
    /// Validates that a specific source table is filtered by a required column.
    /// </summary>
    internal abstract class RequiredColumnFilterRuleBase : AbstractRule
    {
        protected abstract string TargetTableName { get; }

        protected virtual string TargetSchemaName => "dbo";

        protected abstract string RequiredFilterColumnName { get; }

        protected override void ValidateBatch(TSqlBatch node)
        {
            node.AcceptChildren(new QueryValidator(this, ViolationHandlerWithMessage));
        }

        private sealed class QueryValidator : TSqlFragmentVisitor
        {
            private readonly RequiredColumnFilterRuleBase owner;
            private readonly Action<TSqlFragment, string> callback;
            private readonly HashSet<QuerySpecification> analyzedQueries = new HashSet<QuerySpecification>();

            private static bool CanUseUnqualifiedRequiredFilter(
                List<TargetAliasInfo> targetAliases,
                bool hasUnqualifiedRequiredFilter,
                int sourceCount)
            {
                if (!hasUnqualifiedRequiredFilter)
                {
                    return false;
                }

                if (targetAliases.Count != 1)
                {
                    return false;
                }

                if (sourceCount != 1)
                {
                    return false;
                }

                return true;
            }

            public QueryValidator(RequiredColumnFilterRuleBase owner, Action<TSqlFragment, string> callback)
            {
                this.owner = owner;
                this.callback = callback;
            }

            public override void Visit(QuerySpecification node)
            {
                AnalyzeQuery(node);
            }

            private void AnalyzeQuery(QuerySpecification node)
            {
                if (node == null)
                {
                    return;
                }

                if (analyzedQueries.Contains(node))
                {
                    return;
                }

                analyzedQueries.Add(node);

                if (node.FromClause == null)
                {
                    return;
                }

                var sourceCount = GetSourceCount(node.FromClause);

                var targetAliases = new TargetAliasCollector(owner).GetAliases(node.FromClause);
                if (targetAliases.Count == 0)
                {
                    return;
                }

                var aliasesWithTypeFilter = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var hasUnqualifiedRequiredFilter = false;

                hasUnqualifiedRequiredFilter |= CollectAliasesFromWhere(node.WhereClause, aliasesWithTypeFilter);
                hasUnqualifiedRequiredFilter |= CollectAliasesFromJoins(node.FromClause, aliasesWithTypeFilter);

                int n = targetAliases.Count;
                for (int i = 0; i < n; i++)
                {
                    var aliasInfo = targetAliases[i];

                    if (aliasesWithTypeFilter.Contains(aliasInfo.Alias))
                    {
                        continue;
                    }

                    if (CanUseUnqualifiedRequiredFilter(targetAliases, hasUnqualifiedRequiredFilter, sourceCount))
                    {
                        continue;
                    }

                    callback(aliasInfo.Fragment, aliasInfo.Alias);
                }
            }

            private bool CollectAliasesFromWhere(WhereClause where, HashSet<string> aliasesWithTypeFilter)
            {
                if (where == null || where.SearchCondition == null)
                {
                    return false;
                }

                var visitor = new RequiredColumnUsageVisitor(owner, aliasesWithTypeFilter);
                where.SearchCondition.Accept(visitor);
                return visitor.HasUnqualifiedRequiredFilter;
            }

            private bool CollectAliasesFromJoins(FromClause fromClause, HashSet<string> aliasesWithTypeFilter)
            {
                if (fromClause == null)
                {
                    return false;
                }

                var result = false;

                int n = fromClause.TableReferences.Count;
                for (int i = 0; i < n; i++)
                {
                    result |= CollectAliasesFromJoin(fromClause.TableReferences[i], aliasesWithTypeFilter);
                }

                return result;
            }

            private bool CollectAliasesFromJoin(TableReference tableRef, HashSet<string> aliasesWithTypeFilter)
            {
                if (tableRef == null)
                {
                    return false;
                }

                if (tableRef is JoinParenthesisTableReference jp)
                {
                    return CollectAliasesFromJoin(jp.Join, aliasesWithTypeFilter);
                }

                if (tableRef is QualifiedJoin qj)
                {
                    var result = false;

                    if (qj.SearchCondition != null)
                    {
                        var visitor = new RequiredColumnUsageVisitor(owner, aliasesWithTypeFilter);
                        qj.SearchCondition.Accept(visitor);
                        result |= visitor.HasUnqualifiedRequiredFilter;
                    }

                    result |= CollectAliasesFromJoin(qj.FirstTableReference, aliasesWithTypeFilter);
                    result |= CollectAliasesFromJoin(qj.SecondTableReference, aliasesWithTypeFilter);

                    return result;
                }

                if (tableRef is JoinTableReference jt)
                {
                    var result = false;
                    result |= CollectAliasesFromJoin(jt.FirstTableReference, aliasesWithTypeFilter);
                    result |= CollectAliasesFromJoin(jt.SecondTableReference, aliasesWithTypeFilter);
                    return result;
                }

                return false;
            }

            private int GetSourceCount(FromClause fromClause)
            {
                if (fromClause == null)
                {
                    return 0;
                }

                var count = 0;

                int n = fromClause.TableReferences.Count;
                for (int i = 0; i < n; i++)
                {
                    count += GetSourceCount(fromClause.TableReferences[i]);
                }

                return count;
            }

            private int GetSourceCount(TableReference tableRef)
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
            private readonly RequiredColumnFilterRuleBase owner;

            private static string GetAliasOrTableName(NamedTableReference node)
            {
                if (node.Alias != null && !string.IsNullOrWhiteSpace(node.Alias.Value))
                {
                    return node.Alias.Value;
                }

                var ids = node.SchemaObject.Identifiers;
                return ids[ids.Count - 1].Value;
            }

            public TargetAliasCollector(RequiredColumnFilterRuleBase owner)
            {
                this.owner = owner;
            }

            public List<TargetAliasInfo> GetAliases(FromClause fromClause)
            {
                var result = new List<TargetAliasInfo>();

                if (fromClause == null)
                {
                    return result;
                }

                int n = fromClause.TableReferences.Count;
                for (int i = 0; i < n; i++)
                {
                    Collect(fromClause.TableReferences[i], result);
                }

                return result;
            }

            private void Collect(TableReference tableRef, List<TargetAliasInfo> result)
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
                    var alias = GetAliasOrTableName(nt);
                    result.Add(new TargetAliasInfo(alias, nt));
                }
            }

            private bool IsTargetTable(NamedTableReference node)
            {
                if (node == null || node.SchemaObject == null)
                {
                    return false;
                }

                var ids = node.SchemaObject.Identifiers;
                if (ids == null || ids.Count == 0)
                {
                    return false;
                }

                if (ids.Count == 1)
                {
                    return string.Equals(ids[0].Value, owner.TargetTableName, StringComparison.OrdinalIgnoreCase);
                }

                var schema = ids[ids.Count - 2].Value;
                var table = ids[ids.Count - 1].Value;

                return string.Equals(table, owner.TargetTableName, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(schema, owner.TargetSchemaName, StringComparison.OrdinalIgnoreCase);
            }
        }

        private sealed class RequiredColumnUsageVisitor : TSqlFragmentVisitor
        {
            private readonly RequiredColumnFilterRuleBase owner;
            private readonly HashSet<string> aliasesWithTypeFilter;

            public RequiredColumnUsageVisitor(RequiredColumnFilterRuleBase owner, HashSet<string> aliasesWithTypeFilter)
            {
                this.owner = owner;
                this.aliasesWithTypeFilter = aliasesWithTypeFilter;
            }

            public bool HasUnqualifiedRequiredFilter { get; private set; }

            public override void ExplicitVisit(ColumnReferenceExpression node)
            {
                if (node == null || node.MultiPartIdentifier == null)
                {
                    return;
                }

                var ids = node.MultiPartIdentifier.Identifiers;
                if (ids == null || ids.Count == 0)
                {
                    return;
                }

                var columnName = ids[ids.Count - 1].Value;
                if (!string.Equals(columnName, owner.RequiredFilterColumnName, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                if (ids.Count == 1)
                {
                    HasUnqualifiedRequiredFilter = true;
                    return;
                }

                var aliasName = ids[ids.Count - 2].Value;
                if (string.IsNullOrWhiteSpace(aliasName))
                {
                    return;
                }

                aliasesWithTypeFilter.Add(aliasName);
            }
        }
    }
}
