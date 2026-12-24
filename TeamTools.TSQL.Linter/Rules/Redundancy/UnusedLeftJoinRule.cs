using Microsoft.SqlServer.TransactSql.ScriptDom;
using System;
using System.Collections.Generic;
using TeamTools.Common.Linting;

namespace TeamTools.TSQL.Linter.Rules
{
    [RuleIdentity("RD0984", "LEFT_JOIN_UNUSED")]
    internal sealed class UnusedLeftJoinRule : AbstractRule
    {
        public override void Visit(QuerySpecification node)
        {
            if ((node.FromClause?.TableReferences?.Count ?? 0) == 0)
            {
                return;
            }

            var leftJoins = new List<LeftJoinInfo>();
            for (var i = 0; i < node.FromClause.TableReferences.Count; i++)
            {
                CollectLeftJoins(node.FromClause.TableReferences[i], leftJoins);
            }

            if (leftJoins.Count == 0)
            {
                return;
            }

            var context = CollectReferenceContext(node);

            for (var i = 0; i < leftJoins.Count; i++)
            {
                var joinInfo = leftJoins[i];

                if (IsAliasUsedOutsideOwnOn(joinInfo, context))
                {
                    continue;
                }

                // Anti-join pattern: LEFT JOIN ... WHERE right_alias.<col> IS NULL
                if (HasIsNullAntiJoinPattern(joinInfo, context))
                {
                    continue;
                }

                HandleNodeError(joinInfo.Fragment, joinInfo.DisplayAlias);
            }
        }

        private static bool IsAliasUsedOutsideOwnOn(LeftJoinInfo joinInfo, ReferenceContext context)
        {
            foreach (var alias in joinInfo.Aliases)
            {
                if (context.SelectAliases.Contains(alias)
                    || context.WhereAliases.Contains(alias)
                    || context.GroupByAliases.Contains(alias)
                    || context.HavingAliases.Contains(alias)
                    || context.OrderByAliases.Contains(alias)
                    || context.FromAliases.Contains(alias))
                {
                    return true;
                }

                if (context.OnAliasesByCondition.TryGetValue(joinInfo.SearchCondition, out var ownOnAliases))
                {
                    if (IsAliasUsedInOtherOnCondition(alias, joinInfo.SearchCondition, context.OnAliasesByCondition))
                    {
                        return true;
                    }
                }
                else if (context.OnAliasesAll.Contains(alias))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsAliasUsedInOtherOnCondition(
            string alias,
            TSqlFragment ownSearchCondition,
            IDictionary<TSqlFragment, HashSet<string>> onAliasesByCondition)
        {
            foreach (var pair in onAliasesByCondition)
            {
                if (ReferenceEquals(pair.Key, ownSearchCondition))
                {
                    continue;
                }

                if (pair.Value != null && pair.Value.Contains(alias))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasIsNullAntiJoinPattern(LeftJoinInfo joinInfo, ReferenceContext context)
        {
            foreach (var alias in joinInfo.Aliases)
            {
                if (context.WhereIsNullAliases.Contains(alias))
                {
                    return true;
                }
            }

            return false;
        }

        private static ReferenceContext CollectReferenceContext(QuerySpecification query)
        {
            var context = new ReferenceContext();

            var selectVisitor = new AliasUsageVisitor();
            if (query.SelectElements != null)
            {
                for (var i = 0; i < query.SelectElements.Count; i++)
                {
                    query.SelectElements[i].Accept(selectVisitor);
                }
            }

            context.SelectAliases.UnionWith(selectVisitor.ReferencedAliases);

            if (query.WhereClause?.SearchCondition != null)
            {
                var whereVisitor = new AliasUsageVisitor();
                query.WhereClause.SearchCondition.Accept(whereVisitor);
                context.WhereAliases.UnionWith(whereVisitor.ReferencedAliases);
                context.WhereIsNullAliases.UnionWith(whereVisitor.IsNullAliases);
            }

            if (query.GroupByClause?.GroupingSpecifications != null)
            {
                var groupByVisitor = new AliasUsageVisitor();
                for (var i = 0; i < query.GroupByClause.GroupingSpecifications.Count; i++)
                {
                    query.GroupByClause.GroupingSpecifications[i].Accept(groupByVisitor);
                }

                context.GroupByAliases.UnionWith(groupByVisitor.ReferencedAliases);
            }

            if (query.HavingClause?.SearchCondition != null)
            {
                var havingVisitor = new AliasUsageVisitor();
                query.HavingClause.SearchCondition.Accept(havingVisitor);
                context.HavingAliases.UnionWith(havingVisitor.ReferencedAliases);
            }

            if (query.OrderByClause?.OrderByElements != null)
            {
                var orderByVisitor = new AliasUsageVisitor();
                for (var i = 0; i < query.OrderByClause.OrderByElements.Count; i++)
                {
                    query.OrderByClause.OrderByElements[i].Accept(orderByVisitor);
                }

                context.OrderByAliases.UnionWith(orderByVisitor.ReferencedAliases);
            }

            if (query.FromClause?.TableReferences != null)
            {
                for (var i = 0; i < query.FromClause.TableReferences.Count; i++)
                {
                    CollectOnReferences(query.FromClause.TableReferences[i], context);
                    CollectFromReferences(query.FromClause.TableReferences[i], context);
                }
            }

            return context;
        }

        private static void CollectFromReferences(TableReference tableReference, ReferenceContext context)
        {
            if (tableReference == null)
            {
                return;
            }

            if (tableReference is JoinParenthesisTableReference parenthesis)
            {
                CollectFromReferences(parenthesis.Join, context);
                return;
            }

            if (tableReference is QualifiedJoin qualifiedJoin)
            {
                // ON is analyzed separately; here we only collect refs from joined sources,
                // including APPLY right-side expressions and derived tables.
                CollectFromReferences(qualifiedJoin.FirstTableReference, context);
                CollectFromReferences(qualifiedJoin.SecondTableReference, context);
                return;
            }

            if (tableReference is JoinTableReference joinTableReference)
            {
                CollectFromReferences(joinTableReference.FirstTableReference, context);
                CollectFromReferences(joinTableReference.SecondTableReference, context);
                return;
            }

            var visitor = new AliasUsageVisitor();
            tableReference.AcceptChildren(visitor);
            context.FromAliases.UnionWith(visitor.ReferencedAliases);
        }

        private static void CollectOnReferences(TableReference tableReference, ReferenceContext context)
        {
            if (tableReference == null)
            {
                return;
            }

            if (tableReference is JoinParenthesisTableReference parenthesis)
            {
                CollectOnReferences(parenthesis.Join, context);
                return;
            }

            if (tableReference is QualifiedJoin qualifiedJoin)
            {
                if (qualifiedJoin.SearchCondition != null)
                {
                    var onVisitor = new AliasUsageVisitor();
                    qualifiedJoin.SearchCondition.Accept(onVisitor);

                    context.OnAliasesAll.UnionWith(onVisitor.ReferencedAliases);
                    context.OnAliasesByCondition[qualifiedJoin.SearchCondition] = onVisitor.ReferencedAliases;
                }

                CollectOnReferences(qualifiedJoin.FirstTableReference, context);
                CollectOnReferences(qualifiedJoin.SecondTableReference, context);
                return;
            }

            if (tableReference is JoinTableReference joinTableReference)
            {
                CollectOnReferences(joinTableReference.FirstTableReference, context);
                CollectOnReferences(joinTableReference.SecondTableReference, context);
            }
        }

        private static void CollectLeftJoins(TableReference tableReference, IList<LeftJoinInfo> result)
        {
            if (tableReference == null)
            {
                return;
            }

            if (tableReference is JoinParenthesisTableReference parenthesis)
            {
                CollectLeftJoins(parenthesis.Join, result);
                return;
            }

            if (tableReference is QualifiedJoin qualifiedJoin)
            {
                CollectLeftJoins(qualifiedJoin.FirstTableReference, result);
                CollectLeftJoins(qualifiedJoin.SecondTableReference, result);

                if (qualifiedJoin.QualifiedJoinType != QualifiedJoinType.LeftOuter)
                {
                    return;
                }

                var aliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                CollectAliases(qualifiedJoin.SecondTableReference, aliases);
                if (aliases.Count == 0)
                {
                    return;
                }

                result.Add(new LeftJoinInfo(qualifiedJoin, aliases));
                return;
            }

            if (tableReference is JoinTableReference joinTableReference)
            {
                CollectLeftJoins(joinTableReference.FirstTableReference, result);
                CollectLeftJoins(joinTableReference.SecondTableReference, result);
            }
        }

        private static void CollectAliases(TableReference tableReference, ISet<string> aliases)
        {
            if (tableReference == null)
            {
                return;
            }

            if (tableReference is JoinParenthesisTableReference parenthesis)
            {
                CollectAliases(parenthesis.Join, aliases);
                return;
            }

            if (tableReference is JoinTableReference joinTableReference)
            {
                CollectAliases(joinTableReference.FirstTableReference, aliases);
                CollectAliases(joinTableReference.SecondTableReference, aliases);
                return;
            }

            if (tableReference is NamedTableReference namedTableReference)
            {
                if (namedTableReference.Alias != null && !string.IsNullOrWhiteSpace(namedTableReference.Alias.Value))
                {
                    aliases.Add(namedTableReference.Alias.Value);
                    return;
                }

                aliases.Add(namedTableReference.SchemaObject.BaseIdentifier.Value);
                return;
            }

            if (tableReference is QueryDerivedTable derivedTable
                && derivedTable.Alias != null
                && !string.IsNullOrWhiteSpace(derivedTable.Alias.Value))
            {
                aliases.Add(derivedTable.Alias.Value);
                return;
            }

            if (tableReference is SchemaObjectFunctionTableReference functionTable
                && functionTable.Alias != null
                && !string.IsNullOrWhiteSpace(functionTable.Alias.Value))
            {
                aliases.Add(functionTable.Alias.Value);
            }
        }

        private sealed class LeftJoinInfo
        {
            public LeftJoinInfo(QualifiedJoin join, HashSet<string> aliases)
            {
                Fragment = join.SecondTableReference;
                SearchCondition = join.SearchCondition;
                Aliases = aliases;
            }

            public TSqlFragment Fragment { get; }

            public TSqlFragment SearchCondition { get; }

            public HashSet<string> Aliases { get; }

            public string DisplayAlias
            {
                get
                {
                    foreach (var alias in Aliases)
                    {
                        return alias;
                    }

                    return string.Empty;
                }
            }
        }

        private sealed class ReferenceContext
        {
            public HashSet<string> SelectAliases { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public HashSet<string> WhereAliases { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public HashSet<string> WhereIsNullAliases { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public HashSet<string> GroupByAliases { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public HashSet<string> HavingAliases { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public HashSet<string> OrderByAliases { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public HashSet<string> FromAliases { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public HashSet<string> OnAliasesAll { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public Dictionary<TSqlFragment, HashSet<string>> OnAliasesByCondition { get; } = new Dictionary<TSqlFragment, HashSet<string>>();
        }

        private sealed class AliasUsageVisitor : TSqlFragmentVisitor
        {
            public HashSet<string> ReferencedAliases { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public HashSet<string> IsNullAliases { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public override void ExplicitVisit(ColumnReferenceExpression node)
            {
                var alias = ExtractAlias(node);
                if (!string.IsNullOrWhiteSpace(alias))
                {
                    ReferencedAliases.Add(alias);
                }
            }

            public override void ExplicitVisit(SelectStarExpression node)
            {
                // Handles SELECT alias.*
                if (node?.Qualifier?.Identifiers == null || node.Qualifier.Identifiers.Count == 0)
                {
                    return;
                }

                var ids = node.Qualifier.Identifiers;
                var alias = ids[ids.Count - 1].Value;
                if (!string.IsNullOrWhiteSpace(alias))
                {
                    ReferencedAliases.Add(alias);
                }
            }

            public override void ExplicitVisit(BooleanIsNullExpression node)
            {
                if (node == null)
                {
                    return;
                }

                var alias = ExtractAlias(node.Expression as ColumnReferenceExpression);
                if (string.IsNullOrWhiteSpace(alias))
                {
                    return;
                }

                // Both IS NULL and IS NOT NULL mean that alias is used in WHERE.
                ReferencedAliases.Add(alias);

                if (!node.IsNot)
                {
                    IsNullAliases.Add(alias);
                }
            }

            private static string ExtractAlias(ColumnReferenceExpression columnReference)
            {
                if (columnReference?.MultiPartIdentifier?.Identifiers == null)
                {
                    return null;
                }

                var parts = columnReference.MultiPartIdentifier.Identifiers;
                if (parts.Count < 2)
                {
                    return null;
                }

                return parts[parts.Count - 2].Value;
            }
        }
    }
}
