import type { DomainEventCatalogEntry, EventOrigin } from '../types/domain-events.types';

// ─── Helpers ──────────────────────────────────────────────────────────────────

const ALL_ORIGINS: EventOrigin[] = ['api', 'ui', 'integration', 'job'];
const API_INT:     EventOrigin[] = ['api', 'integration'];
const ANY_API:     EventOrigin[] = ['api', 'ui'];
const INT_ONLY:    EventOrigin[] = ['integration'];
const JOB_API:     EventOrigin[] = ['job', 'api'];

// ─── Catalog ──────────────────────────────────────────────────────────────────
//
// Authoritative list of domain events emitted by the Base Instalada system.
// Each entry documents: when the event fires, which aggregate it belongs to,
// schema version, and a representative data example.
//
// Rules:
//   - Never remove an entry from this catalog while the event type is in use.
//   - New fields in `dataExample` must be optional (backward-compatible).
//   - Incompatible changes require a new schemaVersion and a new catalog entry.

export const DOMAIN_EVENT_CATALOG: DomainEventCatalogEntry[] = [

  // ── Integração: Escopo Contratado ──────────────────────────────────────────

  {
    eventType: 'integracao.escopo_contratado_recebido',
    description: 'Lote de escopo contratado recebido pela API antes do processamento.',
    aggregateType: 'integracao',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: INT_ONLY,
    dataExample: {
      importId: 1,
      externalId: 'EXT-001',
      businessUnitId: 1,
      projetoId: 10,
      itemCount: 5,
    },
  },
  {
    eventType: 'integracao.escopo_contratado_processado',
    description: 'Lote de escopo contratado processado sem erros.',
    aggregateType: 'integracao',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: INT_ONLY,
    dataExample: {
      importId: 1,
      externalId: 'EXT-001',
      processados: 5,
      erros: 0,
    },
  },
  {
    eventType: 'integracao.escopo_contratado_processado_com_erros',
    description: 'Lote de escopo contratado processado com falhas parciais.',
    aggregateType: 'integracao',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: INT_ONLY,
    dataExample: {
      importId: 1,
      externalId: 'EXT-001',
      processados: 3,
      erros: 2,
      errosDetalhe: [{ item: 'SN-001', motivo: 'Modelo não encontrado' }],
    },
  },
  {
    eventType: 'integracao.escopo_contratado_item_criado',
    description: 'Item de escopo contratado criado com sucesso.',
    aggregateType: 'integracao',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: INT_ONLY,
    dataExample: {
      importId: 1,
      escopoItemId: 50,
      projetoId: 10,
      contratoId: 20,
      modeloId: 5,
      quantidade: 10,
    },
  },
  {
    eventType: 'integracao.escopo_contratado_item_atualizado',
    description: 'Item de escopo contratado atualizado por idempotência.',
    aggregateType: 'integracao',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: INT_ONLY,
    dataExample: {
      importId: 1,
      escopoItemId: 50,
      projetoId: 10,
      quantidadeAnterior: 8,
      quantidadeNova: 10,
    },
  },
  {
    eventType: 'integracao.escopo_contratado_item_rejeitado',
    description: 'Item de escopo contratado rejeitado por erro de validação.',
    aggregateType: 'integracao',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: INT_ONLY,
    dataExample: {
      importId: 1,
      itemIndex: 2,
      motivo: 'Modelo não encontrado',
      dadosRecebidos: { modeloCodigo: 'MOD-999' },
    },
  },
  {
    eventType: 'integracao.escopo_contratado_ciclos_pendentes_criados',
    description: 'Ciclos PENDENTE criados para um item de escopo contratado.',
    aggregateType: 'integracao',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: INT_ONLY,
    dataExample: {
      importId: 1,
      escopoItemId: 50,
      projetoId: 10,
      contratoId: 20,
      ciclosCriados: 3,
      cicloIds: [101, 102, 103],
    },
  },

  // ── Ativo ──────────────────────────────────────────────────────────────────

  {
    eventType: 'ativo.criado',
    description: 'Novo ativo cadastrado no sistema.',
    aggregateType: 'ativo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      ativoId: 55,
      descricao: 'Notebook Dell',
      numeroSerie: 'SN-12345',
      fabricanteId: 2,
      modeloId: 8,
    },
  },
  {
    eventType: 'ativo.alterado',
    description: 'Dados do ativo editados (sem mudança de modelo, número de série ou baixa).',
    aggregateType: 'ativo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      ativoId: 55,
      changes: [{ field: 'descricao', oldValue: 'Notebook Dell antigo', newValue: 'Notebook Dell' }],
    },
  },
  {
    eventType: 'ativo.criado_pendente_por_integracao',
    description: 'Ativo planejado criado por integração de Escopo Contratado (número de série null, origem ESCOPO_CONTRATADO).',
    aggregateType: 'ativo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: INT_ONLY,
    dataExample: {
      ativoId: 56,
      modeloId: 8,
      projetoId: 10,
      contratoId: 20,
      importId: 1,
    },
  },
  {
    eventType: 'ativo.numero_serie_alterado',
    description: 'Número de série físico do ativo foi alterado.',
    aggregateType: 'ativo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      ativoId: 55,
      numeroSerieAnterior: 'SN-OLD',
      numeroSerieNovo: 'SN-NEW',
      changes: [{ field: 'numero_serie', oldValue: 'SN-OLD', newValue: 'SN-NEW' }],
    },
  },
  {
    eventType: 'ativo.numero_serie_logico_alterado',
    description: 'Número de série lógico (secundário) do ativo foi alterado.',
    aggregateType: 'ativo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      ativoId: 55,
      numeroSerieLogicoAnterior: 'LSN-OLD',
      numeroSerieLogicoNovo: 'LSN-NEW',
      changes: [{ field: 'numero_serie_logico', oldValue: 'LSN-OLD', newValue: 'LSN-NEW' }],
    },
  },
  {
    eventType: 'ativo.modelo_alterado',
    description: 'Modelo do ativo alterado, rederivando fabricante, tipo e tecnologia.',
    aggregateType: 'ativo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      ativoId: 55,
      modeloAnteriorId: 7,
      modeloNovoId: 8,
      fabricanteNovoId: 2,
      tipoAtivoNovoId: 3,
      tecnologiaNovaId: 1,
      changes: [{ field: 'modelo_id', oldValue: 7, newValue: 8 }],
    },
  },
  {
    eventType: 'ativo.codigo_terceiros_alterado',
    description: 'Código de terceiros do ativo foi alterado.',
    aggregateType: 'ativo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      ativoId: 55,
      codigoTerceirosAnterior: 'EXT-001',
      codigoTerceirosNovo: 'EXT-002',
      changes: [{ field: 'codigo_terceiros', oldValue: 'EXT-001', newValue: 'EXT-002' }],
    },
  },
  {
    eventType: 'ativo.baixado',
    description: 'Ativo baixado/desativado permanentemente.',
    aggregateType: 'ativo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      ativoId: 55,
      motivoBaixa: 'Equipamento inoperante',
    },
  },

  // ── Ciclo / Base Instalada ─────────────────────────────────────────────────

  {
    eventType: 'ciclo.criado',
    description: 'Novo ciclo criado manualmente via UI ou API.',
    aggregateType: 'ciclo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      cicloId: 123,
      cicloCodigo: 'BI-2026-000123',
      ativoId: 55,
      clienteId: 10,
      projetoId: 20,
      contratoId: 30,
      localidadeId: 40,
      statusInicial: 'PENDENTE',
    },
  },
  {
    eventType: 'ciclo.criado_pendente_por_integracao',
    description: 'Ciclo PENDENTE criado automaticamente por integração de Escopo Contratado.',
    aggregateType: 'ciclo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: INT_ONLY,
    dataExample: {
      cicloId: 124,
      cicloCodigo: 'BI-2026-000124',
      ativoId: 56,
      projetoId: 20,
      contratoId: 30,
      importId: 1,
      escopoItemId: 50,
    },
  },
  {
    eventType: 'ciclo.pendente_criado',
    description: 'Ciclo criado com status inicial PENDENTE (qualquer origem).',
    aggregateType: 'ciclo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ALL_ORIGINS,
    dataExample: {
      cicloId: 123,
      cicloCodigo: 'BI-2026-000123',
      ativoId: 55,
      projetoId: 20,
    },
  },
  {
    eventType: 'ciclo.alterado',
    description: 'Dados do ciclo editados sem mudança de status.',
    aggregateType: 'ciclo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      cicloId: 123,
      cicloCodigo: 'BI-2026-000123',
      alteracoes: ['observacao'],
      changes: [{ field: 'observacao', oldValue: 'Obs antiga', newValue: 'Obs nova' }],
    },
  },
  {
    eventType: 'ciclo.status_alterado',
    description: 'Status do ciclo da base instalada foi alterado.',
    aggregateType: 'ciclo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ALL_ORIGINS,
    dataExample: {
      cicloId: 123,
      cicloCodigo: 'BI-2026-000123',
      ativoId: 55,
      clienteId: 10,
      projetoId: 20,
      contratoId: 30,
      localidadeId: 40,
      statusAnterior: 'PENDENTE',
      statusNovo: 'EM_IMPLANTACAO',
      changes: [{ field: 'status', oldValue: 'PENDENTE', newValue: 'EM_IMPLANTACAO' }],
    },
  },
  {
    eventType: 'ciclo.em_implantacao',
    description: 'Ciclo avançou para o status EM_IMPLANTACAO.',
    aggregateType: 'ciclo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      cicloId: 123,
      cicloCodigo: 'BI-2026-000123',
      ativoId: 55,
      projetoId: 20,
    },
  },
  {
    eventType: 'ciclo.ativado',
    description: 'Ciclo avançou para o status ATIVO.',
    aggregateType: 'ciclo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      cicloId: 123,
      cicloCodigo: 'BI-2026-000123',
      ativoId: 55,
      projetoId: 20,
    },
  },
  {
    eventType: 'ciclo.devolucao_solicitada',
    description: 'Devolução solicitada; ciclo entrou em EM_PROCESSO_DEVOLUCAO.',
    aggregateType: 'ciclo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      cicloId: 123,
      cicloCodigo: 'BI-2026-000123',
      ativoId: 55,
      projetoId: 20,
      motivoDevolucao: 'Fim de contrato',
    },
  },
  {
    eventType: 'ciclo.devolvido',
    description: 'Ativo devolvido; ciclo encerrado com status DEVOLVIDO.',
    aggregateType: 'ciclo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      cicloId: 123,
      cicloCodigo: 'BI-2026-000123',
      ativoId: 55,
      projetoId: 20,
    },
  },
  {
    eventType: 'ciclo.encerrado',
    description: 'Ciclo encerrado com status final (DEVOLVIDO, ENCERRADO ou CANCELADO via encerramento administrativo).',
    aggregateType: 'ciclo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      cicloId: 123,
      cicloCodigo: 'BI-2026-000123',
      ativoId: 55,
      projetoId: 20,
      statusFinal: 'DEVOLVIDO',
    },
  },
  {
    eventType: 'ciclo.cancelado',
    description: 'Ciclo cancelado.',
    aggregateType: 'ciclo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      cicloId: 123,
      cicloCodigo: 'BI-2026-000123',
      ativoId: 55,
      motivo: 'Erro de cadastro',
    },
  },
  {
    eventType: 'ciclo.nf_envio_alterada',
    description: 'Dados da NF de envio do ciclo foram alterados.',
    aggregateType: 'ciclo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      cicloId: 123,
      cicloCodigo: 'BI-2026-000123',
      nfSaida: '000123',
      nfSaidaSerie: '1',
      filialSaidaId: 3,
    },
  },
  {
    eventType: 'ciclo.nf_devolucao_alterada',
    description: 'Dados da NF de devolução do ciclo foram alterados.',
    aggregateType: 'ciclo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      cicloId: 123,
      cicloCodigo: 'BI-2026-000123',
      nfDevolucao: '000456',
      nfDevolucaoSerie: '1',
    },
  },
  {
    eventType: 'ciclo.dados_fiscais_alterados',
    description: 'Campos fiscais do ciclo foram alterados (nf_saida, serie, filial, data, chave_acesso, observacao).',
    aggregateType: 'ciclo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      cicloId: 123,
      cicloCodigo: 'BI-2026-000123',
      camposAlterados: ['nf_saida', 'data_nf_saida'],
      novosDados: { nf_saida: '000123', data_nf_saida: '2026-01-15' },
      changes: [
        { field: 'nf_saida', oldValue: null, newValue: '000123' },
        { field: 'data_nf_saida', oldValue: null, newValue: '2026-01-15' },
      ],
    },
  },
  {
    eventType: 'ciclo.localidade_alterada',
    description: 'Localidade do ciclo foi alterada.',
    aggregateType: 'ciclo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      cicloId: 123,
      cicloCodigo: 'BI-2026-000123',
      localidadeAnterior: 40,
      localidadeNova: 41,
      changes: [{ field: 'localidade_id', oldValue: 40, newValue: 41 }],
    },
  },
  {
    eventType: 'ciclo.troca_tecnica_vinculada',
    description: 'Troca técnica vinculada ao ciclo (novo ciclo substitui ciclo anterior).',
    aggregateType: 'ciclo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      novoCicloId: 124,
      novoCicloCodigo: 'BI-2026-000124',
      novoAtivoId: 56,
      cicloSubstituidoId: 123,
      clienteId: 10,
      projetoId: 20,
      contratoId: 30,
      localidadeId: 40,
    },
  },
  {
    eventType: 'ciclo.troca_tecnica_iniciada',
    description: 'Troca técnica habilitada e ciclo substituído definido.',
    aggregateType: 'ciclo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      novoCicloId: 124,
      novoCicloCodigo: 'BI-2026-000124',
      novoAtivoId: 56,
      cicloSubstituidoId: 123,
      clienteId: 10,
      projetoId: 20,
      contratoId: 30,
      localidadeId: 40,
    },
  },
  {
    eventType: 'ciclo.troca_tecnica_alterada',
    description: 'Ciclo substituído da troca técnica foi alterado (troca já estava ativa).',
    aggregateType: 'ciclo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      cicloId: 124,
      cicloCodigo: 'BI-2026-000124',
      cicloSubstituidoAnteriorId: 123,
      cicloSubstituidoNovoId: 125,
      changes: [{ field: 'ciclo_substituto_id', oldValue: 123, newValue: 125 }],
    },
  },
  {
    eventType: 'ciclo.troca_tecnica_removida',
    description: 'Troca técnica removida do ciclo.',
    aggregateType: 'ciclo',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      cicloId: 124,
      cicloCodigo: 'BI-2026-000124',
      cicloSubstituidoRemovidoId: 123,
    },
  },

  // ── Cadastros: Modelos de Ativo ────────────────────────────────────────────

  {
    eventType: 'modelo_ativo.criado',
    description: 'Novo modelo de ativo cadastrado.',
    aggregateType: 'modelo_ativo',
    schemaVersion: '1.0',
    requiresBusinessUnit: false,
    origins: ANY_API,
    dataExample: {
      modeloId: 8,
      nome: 'Notebook Latitude 5520',
      fabricanteId: 2,
      tipoAtivoId: 3,
      tecnologiaId: 1,
    },
  },
  {
    eventType: 'modelo_ativo.alterado',
    description: 'Modelo de ativo editado (sem mudança de part_number ou codigo_terceiros).',
    aggregateType: 'modelo_ativo',
    schemaVersion: '1.0',
    requiresBusinessUnit: false,
    origins: ANY_API,
    dataExample: {
      modeloId: 8,
      alteracoes: { nome: 'Latitude 5530', descricao: 'Atualizado' },
      changes: [{ field: 'nome', oldValue: 'Latitude 5520', newValue: 'Latitude 5530' }],
    },
  },
  {
    eventType: 'modelo_ativo.part_number_alterado',
    description: 'Part number do modelo de ativo foi alterado.',
    aggregateType: 'modelo_ativo',
    schemaVersion: '1.0',
    requiresBusinessUnit: false,
    origins: ANY_API,
    dataExample: {
      modeloId: 8,
      partNumberAnterior: 'PN-OLD',
      partNumberNovo: 'PN-NEW',
      changes: [{ field: 'part_number', oldValue: 'PN-OLD', newValue: 'PN-NEW' }],
    },
  },
  {
    eventType: 'modelo_ativo.codigo_terceiros_alterado',
    description: 'Código de terceiros do modelo de ativo foi alterado.',
    aggregateType: 'modelo_ativo',
    schemaVersion: '1.0',
    requiresBusinessUnit: false,
    origins: ANY_API,
    dataExample: {
      modeloId: 8,
      codigoTerceirosAnterior: 'EXT-OLD',
      codigoTerceirosNovo: 'EXT-NEW',
      changes: [{ field: 'codigo_terceiros', oldValue: 'EXT-OLD', newValue: 'EXT-NEW' }],
    },
  },

  // ── Cadastros: Fabricante / Tecnologia / Tipo Ativo ───────────────────────

  {
    eventType: 'fabricante.criado',
    description: 'Novo fabricante cadastrado.',
    aggregateType: 'fabricante',
    schemaVersion: '1.0',
    requiresBusinessUnit: false,
    origins: ANY_API,
    dataExample: { fabricanteId: 2, nome: 'Dell' },
  },
  {
    eventType: 'fabricante.codigo_terceiros_alterado',
    description: 'Código de terceiros do fabricante foi alterado.',
    aggregateType: 'fabricante',
    schemaVersion: '1.0',
    requiresBusinessUnit: false,
    origins: ANY_API,
    dataExample: {
      fabricanteId: 2,
      codigoTerceirosAnterior: null,
      codigoTerceirosNovo: 'DELL-ERP',
      changes: [{ field: 'codigo_terceiros', oldValue: null, newValue: 'DELL-ERP' }],
    },
  },
  {
    eventType: 'tecnologia.criada',
    description: 'Nova tecnologia cadastrada.',
    aggregateType: 'tecnologia',
    schemaVersion: '1.0',
    requiresBusinessUnit: false,
    origins: ANY_API,
    dataExample: { tecnologiaId: 1, nome: 'Notebook' },
  },
  {
    eventType: 'tecnologia.codigo_terceiros_alterado',
    description: 'Código de terceiros da tecnologia foi alterado.',
    aggregateType: 'tecnologia',
    schemaVersion: '1.0',
    requiresBusinessUnit: false,
    origins: ANY_API,
    dataExample: {
      tecnologiaId: 1,
      codigoTerceirosAnterior: null,
      codigoTerceirosNovo: 'NB',
      changes: [{ field: 'codigo_terceiros', oldValue: null, newValue: 'NB' }],
    },
  },
  {
    eventType: 'tipo_ativo.criado',
    description: 'Novo tipo de ativo cadastrado.',
    aggregateType: 'tipo_ativo',
    schemaVersion: '1.0',
    requiresBusinessUnit: false,
    origins: ANY_API,
    dataExample: { tipoAtivoId: 3, nome: 'Computador' },
  },
  {
    eventType: 'tipo_ativo.codigo_terceiros_alterado',
    description: 'Código de terceiros do tipo de ativo foi alterado.',
    aggregateType: 'tipo_ativo',
    schemaVersion: '1.0',
    requiresBusinessUnit: false,
    origins: ANY_API,
    dataExample: {
      tipoAtivoId: 3,
      codigoTerceirosAnterior: null,
      codigoTerceirosNovo: 'COMP',
      changes: [{ field: 'codigo_terceiros', oldValue: null, newValue: 'COMP' }],
    },
  },

  // ── Cadastros: Cliente / Projeto / Contrato ────────────────────────────────

  {
    eventType: 'cliente.criado',
    description: 'Novo cliente cadastrado.',
    aggregateType: 'cliente',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: { clienteId: 10, razaoSocial: 'Cliente S.A.', cnpj: '00000000000100' },
  },
  {
    eventType: 'cliente.alterado',
    description: 'Dados do cliente editados.',
    aggregateType: 'cliente',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      clienteId: 10,
      camposAlterados: ['razao_social'],
      changes: [{ field: 'razao_social', oldValue: 'Cliente Antigo Ltda', newValue: 'Cliente S.A.' }],
    },
  },
  {
    eventType: 'projeto.criado',
    description: 'Novo projeto cadastrado.',
    aggregateType: 'projeto',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: { projetoId: 20, codigoProjeto: 'PRJ-001', nomeProjeto: 'Projeto Alpha' },
  },
  {
    eventType: 'projeto.alterado',
    description: 'Dados do projeto editados.',
    aggregateType: 'projeto',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      projetoId: 20,
      camposAlterados: ['nome_projeto'],
      changes: [{ field: 'nome_projeto', oldValue: 'Projeto Antigo', newValue: 'Projeto Alpha' }],
    },
  },
  {
    eventType: 'projeto.cliente_vinculado',
    description: 'Cliente associado ao projeto.',
    aggregateType: 'projeto',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: { projetoId: 20, clienteId: 10 },
  },
  {
    eventType: 'projeto.cliente_desvinculado',
    description: 'Cliente removido do projeto.',
    aggregateType: 'projeto',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: { projetoId: 20, clienteId: 10 },
  },
  {
    eventType: 'projeto.clientes_sincronizados',
    description: 'Lista de clientes do projeto sincronizada completamente.',
    aggregateType: 'projeto',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      projetoId: 20,
      clienteIdsAntes: [10],
      clienteIdsDepois: [10, 15],
      adicionados: [15],
      removidos: [],
    },
  },
  {
    eventType: 'contrato.criado',
    description: 'Novo contrato cadastrado.',
    aggregateType: 'contrato',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: { contratoId: 30, codigoContrato: 'CTR-001', projetoId: 20 },
  },
  {
    eventType: 'contrato.alterado',
    description: 'Dados do contrato editados.',
    aggregateType: 'contrato',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      contratoId: 30,
      camposAlterados: ['descricao'],
      changes: [{ field: 'descricao', oldValue: 'Descrição antiga', newValue: 'Descrição nova' }],
    },
  },

  // ── Cadastros: Localidade / Filial ─────────────────────────────────────────

  {
    eventType: 'localidade.criada',
    description: 'Nova localidade criada.',
    aggregateType: 'localidade',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: { localidadeId: 40, codigoLocalidade: 'LOC-001', projetoId: 20 },
  },
  {
    eventType: 'localidade.alterada',
    description: 'Dados da localidade editados.',
    aggregateType: 'localidade',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      localidadeId: 40,
      camposAlterados: ['cidade'],
      changes: [{ field: 'cidade', oldValue: 'São Paulo', newValue: 'Barueri' }],
    },
  },
  {
    eventType: 'filial.criada',
    description: 'Nova filial criada.',
    aggregateType: 'filial',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: { filialId: 3, codigoFilial: 'FIL-001', cnpj: '00000000000200' },
  },
  {
    eventType: 'filial.alterada',
    description: 'Dados da filial editados.',
    aggregateType: 'filial',
    schemaVersion: '1.0',
    requiresBusinessUnit: true,
    origins: ANY_API,
    dataExample: {
      filialId: 3,
      camposAlterados: ['nome'],
      changes: [{ field: 'nome', oldValue: 'Filial Antiga', newValue: 'Filial Barueri' }],
    },
  },

  // ── Usuários / Aprovação ───────────────────────────────────────────────────

  {
    eventType: 'usuario.aprovado',
    description: 'Usuário aprovado administrativamente.',
    aggregateType: 'usuario',
    schemaVersion: '1.0',
    requiresBusinessUnit: false,
    origins: JOB_API,
    dataExample: {
      userId: 100,
      email: 'user@empresa.com',
      authType: 'local',
      roleId: 2,
      buId: 1,
    },
  },
  {
    eventType: 'usuario.rejeitado',
    description: 'Usuário rejeitado administrativamente.',
    aggregateType: 'usuario',
    schemaVersion: '1.0',
    requiresBusinessUnit: false,
    origins: JOB_API,
    dataExample: {
      userId: 100,
      email: 'user@empresa.com',
      motivo: 'Não autorizado pelo gestor',
    },
  },
];

// ─── Lookup helpers ───────────────────────────────────────────────────────────

const _catalogIndex = new Map<string, DomainEventCatalogEntry>(
  DOMAIN_EVENT_CATALOG.map((e) => [e.eventType, e]),
);

/** Returns the catalog entry for an eventType, or null if unknown. */
export function getDomainEventCatalogEntry(eventType: string): DomainEventCatalogEntry | null {
  return _catalogIndex.get(eventType) ?? null;
}

/** Returns true if the eventType is registered in the catalog. */
export function isKnownEventType(eventType: string): boolean {
  return _catalogIndex.has(eventType);
}

/** Returns all registered event types as a sorted array. */
export function listEventTypes(): string[] {
  return Array.from(_catalogIndex.keys()).sort();
}
