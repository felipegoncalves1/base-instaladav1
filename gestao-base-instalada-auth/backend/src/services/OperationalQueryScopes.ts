import type { Knex } from 'knex';
import type { OperationalScope } from './OperationalScopeService';

type QueryBuilder = Knex.QueryBuilder<any, any>;

interface ApplyProjectScopeOptions {
  projectColumnName?: string;
  allowEmptyProjects?: boolean;
}

function resolveAliasFromColumn(columnName?: string): string | undefined {
  if (!columnName || !columnName.includes('.')) {
    return undefined;
  }

  return columnName.substring(0, columnName.lastIndexOf('.'));
}

export function applySoftDeleteScope<T extends QueryBuilder>(query: T, aliasOrTable?: string): T {
  const deletedAtColumn = aliasOrTable ? `${aliasOrTable}.deleted_at` : 'deleted_at';
  query.whereNull(deletedAtColumn);
  return query;
}

export function applyBusinessUnitScope<T extends QueryBuilder>(
  query: T,
  businessUnitId: number,
  columnName = 'business_unit_id'
): T {
  query.where(columnName, businessUnitId);
  return applySoftDeleteScope(query, resolveAliasFromColumn(columnName));
}

export function applyProjectScope<T extends QueryBuilder>(
  query: T,
  scope: OperationalScope,
  options: ApplyProjectScopeOptions = {}
): T {
  if (scope.isGlobalBuAccess) {
    return query;
  }

  const projectColumnName = options.projectColumnName || 'projeto_id';

  if (scope.allowedProjectIds.length === 0) {
    query.whereRaw('1 = 0');
    return query;
  }

  query.andWhere((builder) => {
    builder.whereIn(projectColumnName, scope.allowedProjectIds);

    if (options.allowEmptyProjects) {
      builder.orWhereNull(projectColumnName);
    }
  });

  return query;
}
