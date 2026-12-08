import { diffValues, entryType } from '../services/HistoryService';

describe('histórico — tipo do evento', () => {
  it('criação, exclusão e alteração pelo nome da ação e pelos valores', () => {
    expect(entryType('criacao_cliente', null, { razao_social: 'Acme' })).toBe('create');
    expect(entryType('exclusao_cliente', { razao_social: 'Acme' }, null)).toBe('delete');
    expect(entryType('edicao_cliente', { status: 'ATIVO' }, { status: 'INATIVO' })).toBe('update');
    expect(entryType('qualquer', null, { a: 1 })).toBe('create');
  });
});

describe('histórico — campo a campo', () => {
  it('alteração: só o que veio no novo e mudou; sem campos técnicos', () => {
    const changes = diffValues('update',
      { razao_social: 'Acme', cnpj: '11222333000181', status: 'ATIVO' },
      { razao_social: 'Acme SA', status: 'ATIVO', updated_at: '2026-11-26' });
    expect(changes).toEqual([{ field: 'razao_social', oldValue: 'Acme', newValue: 'Acme SA' }]);
  });

  it('criação lista os valores informados (sem vazios); exclusão, os valores anteriores', () => {
    expect(diffValues('create', null, { nome: 'Loja 1', codigo: '', business_unit_id: 1 }))
      .toEqual([{ field: 'nome', oldValue: null, newValue: 'Loja 1' }]);
    expect(diffValues('delete', { nome: 'Loja 1' }, null))
      .toEqual([{ field: 'nome', oldValue: 'Loja 1', newValue: null }]);
  });

  it('listas (ex.: projetos vinculados) comparadas pelo conteúdo', () => {
    expect(diffValues('update', { projetoIds: [1, 2] }, { projetoIds: [1, 2] })).toEqual([]);
    expect(diffValues('update', { projetoIds: [1] }, { projetoIds: [1, 2] }))
      .toEqual([{ field: 'projetoIds', oldValue: [1], newValue: [1, 2] }]);
  });
});
