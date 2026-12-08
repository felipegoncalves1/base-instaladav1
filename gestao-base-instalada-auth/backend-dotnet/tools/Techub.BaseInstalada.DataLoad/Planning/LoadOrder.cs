using Techub.BaseInstalada.DataLoad.Schema;

namespace Techub.BaseInstalada.DataLoad.Planning;

/// <summary>
/// Ordem de cópia pelas FKs do modelo: uma tabela só depois das tabelas que ela referencia (ordenação topológica; empate pelo nome, para a ordem
/// ser sempre a mesma). FK para a própria tabela não conta (a coluna é gravada depois — <see cref="TableSchema.DeferredColumns"/>). Ciclo entre
/// tabelas diferentes = erro (o modelo da Base Instalada não tem nenhum). A exclusão (<c>--truncate-target</c>) usa a ordem inversa.
/// </summary>
public static class LoadOrder
{
    public static IReadOnlyList<TableSchema> Sort(IReadOnlyList<TableSchema> tables)
    {
        var byName = tables.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);
        var pending = tables.ToDictionary(
            t => t.Name,
            t => t.ForeignKeys.Where(f => !f.IsSelfReference && byName.ContainsKey(f.PrincipalTable)).Select(f => byName[f.PrincipalTable].Name)
                .ToHashSet(StringComparer.OrdinalIgnoreCase),
            StringComparer.OrdinalIgnoreCase);
        var ordered = new List<TableSchema>(tables.Count);
        var ready = new SortedSet<string>(pending.Where(p => p.Value.Count == 0).Select(p => p.Key), StringComparer.Ordinal);
        while (ready.Count > 0)
        {
            var next = ready.Min!;
            ready.Remove(next);
            ordered.Add(byName[next]);
            pending.Remove(next);
            foreach (var (name, dependencies) in pending)
                if (dependencies.Remove(next) && dependencies.Count == 0) ready.Add(name);
        }
        if (pending.Count > 0)
            throw new InvalidOperationException(
                $"Ciclo de FKs entre tabelas: {string.Join(", ", pending.Keys.OrderBy(k => k, StringComparer.Ordinal))}. Defina qual coluna gravar depois.");
        return ordered;
    }
}
