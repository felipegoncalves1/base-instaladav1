import db from '../config/db';

// Builds the full current-state "snapshot" of an entity (all fields, including
// resolved names for FK ids) to embed in domain event payloads. Events already
// carry a `changes` array describing what was altered — these snapshots add what
// the entity looks like *now*, so a consumer never has to call back into the API
// just to know a fabricante's name or an ativo's serial number.

export class EntitySnapshotService {
  static async getAtivoSnapshot(
    ativoId: number,
    trx?: any,
    opts: { includeCicloAtual?: boolean } = {},
  ): Promise<Record<string, any> | null> {
    const q = (trx ?? db)('ativos as a')
      .leftJoin('fabricantes as f', 'f.id', 'a.fabricante_id')
      .leftJoin('tecnologias as t', 't.id', 'a.tecnologia_id')
      .leftJoin('modelos_ativo as m', 'm.id', 'a.modelo_id')
      .leftJoin('tipos_ativo as ta', 'ta.id', 'a.tipo_ativo_id')
      .leftJoin('business_units as bu', 'bu.id', 'a.business_unit_id')
      .where('a.id', ativoId)
      .select(
        'a.id as ativoId', 'a.descricao as ativoDescricao', 'a.codigo_terceiros as ativoCodigoTerceiros',
        'a.numero_serie as ativoNumeroSerie', 'a.numero_serie_logico as ativoNumeroSerieLogico',
        'a.patrimonio as ativoPatrimonio', 'a.status as ativoStatus',
        'a.escopo_contratado_item_id as escopoContratadoItemId',
        'a.integration_import_id as integrationImportId', 'a.origem_integracao as origemIntegracao',
        'f.id as fabricanteId', 'f.nome as fabricanteNome',
        't.id as tecnologiaId', 't.nome as tecnologiaNome',
        'm.id as modeloAtivoId', 'm.nome as modeloAtivoNome',
        'm.part_number as modeloAtivoPartNumber', 'm.codigo_terceiros as modeloAtivoCodigoTerceiros',
        'ta.id as tipoAtivoId', 'ta.nome as tipoAtivoNome',
        'a.business_unit_id as businessUnitId', 'bu.code as businessUnitCodigo', 'bu.name as businessUnitNome',
      )
      .first();

    const row = (await q) ?? null;
    if (!row) return null;
    if (!opts.includeCicloAtual) return row;

    // The ativo's current active ciclo (if any) — carries the contract, address,
    // vigência and NF data that don't belong on the ativo itself (an ativo can
    // pass through many ciclos over its life, at different clients/addresses).
    const cicloAtualRow = await (trx ?? db)('base_instalada_ciclos')
      .where({ ativo_id: ativoId, situacao: 'ATIVO' })
      .whereNull('deleted_at')
      .orderBy('id', 'desc')
      .first();
    const cicloAtual = cicloAtualRow
      ? await EntitySnapshotService.getCicloSnapshot(cicloAtualRow.id, trx, { includeAtivo: false })
      : null;

    return { ...row, cicloAtual };
  }

  static async getCicloSnapshot(
    cicloId: number,
    trx?: any,
    opts: { includeAtivo?: boolean } = {},
  ): Promise<Record<string, any> | null> {
    const ciclo = await (trx ?? db)('base_instalada_ciclos as c')
      .leftJoin('clientes as cl', 'cl.id', 'c.cliente_id')
      .leftJoin('projetos as p', 'p.id', 'c.projeto_id')
      .leftJoin('contratos as co', 'co.id', 'c.contrato_id')
      .leftJoin('localidades as l', 'l.id', 'c.localidade_id')
      .leftJoin('filiais as fi', 'fi.id', 'c.filial_saida_id')
      .leftJoin('business_units as bu', 'bu.id', 'c.business_unit_id')
      .where('c.id', cicloId)
      .select(
        'c.id as cicloId', 'c.ciclo_codigo as cicloCodigo', 'c.status as cicloStatus',
        'c.status_operacional as cicloStatusOperacional', 'c.situacao as cicloSituacao',
        'c.monitoramento as monitoramento', 'c.motivo_monitoramento as motivoMonitoramento',
        'c.ativo_id as ativoId',
        'c.cliente_id as clienteId', 'cl.razao_social as clienteNome',
        'c.projeto_id as projetoId', 'p.nome_projeto as projetoNome', 'p.codigo_projeto as projetoCodigo',
        'c.contrato_id as contratoId', 'co.numero_contrato as contratoNumero',
        'co.tipo as contratoTipo', 'co.data_inicio as contratoDataInicio', 'co.data_fim as contratoDataFim',
        'c.localidade_id as localidadeId', 'l.nome as localidadeNome', 'l.codigo_localidade as localidadeCodigo',
        'l.endereco as localidadeEndereco', 'l.numero as localidadeNumero', 'l.complemento as localidadeComplemento',
        'l.bairro as localidadeBairro', 'l.cidade as localidadeCidade', 'l.estado as localidadeEstado',
        'l.cep as localidadeCep',
        'c.id_pricing as idPricing', 'c.numero_serial_logico as numeroSerialLogico',
        'c.filial_saida_id as filialSaidaId', 'fi.nome as filialSaidaNome',
        'c.nf_saida as nfSaida', 'c.nf_saida_serie as nfSaidaSerie', 'c.data_nf_saida as dataNfSaida',
        'c.chave_acesso_nf_saida as chaveAcessoNfSaida', 'c.observacao_fiscal as observacaoFiscal',
        'c.xml_nf as xmlNf',
        'c.nf_devolucao as nfDevolucao', 'c.nf_devolucao_numero as nfDevolucaoNumero',
        'c.nf_devolucao_serie as nfDevolucaoSerie', 'c.nf_devolucao_data_emissao as nfDevolucaoDataEmissao',
        'c.nf_devolucao_chave_acesso as nfDevolucaoChaveAcesso', 'c.nf_devolucao_xml as nfDevolucaoXml',
        'c.nf_devolucao_filial_entrada_id as nfDevolucaoFilialEntradaId',
        'c.nf_devolucao_observacao as nfDevolucaoObservacao',
        'c.troca_tecnica as trocaTecnica', 'c.ciclo_substituto_id as cicloSubstitutoId',
        'c.observacao as observacao', 'c.localizacao as localizacao',
        'c.valor_amortizacao as valorAmortizacao', 'c.parcela_total as parcelaTotal',
        'c.parcela_atual as parcelaAtual', 'c.saldo_residual as saldoResidual',
        'c.data_inicio as dataInicio', 'c.data_fim as dataFim', 'c.data_ativacao as dataAtivacao',
        'c.data_prevista_implantacao as dataPrevistaImplantacao',
        'c.data_solicitacao_devolucao as dataSolicitacaoDevolucao', 'c.data_devolucao as dataDevolucao',
        'c.data_cancelamento as dataCancelamento', 'c.data_encerramento as dataEncerramento',
        'c.motivo_devolucao as motivoDevolucao', 'c.motivo_cancelamento as motivoCancelamento',
        'c.motivo_encerramento as motivoEncerramento', 'c.justificativa_transicao as justificativaTransicao',
        'c.escopo_contratado_item_id as escopoContratadoItemId',
        'c.integration_import_id as integrationImportId', 'c.origem_integracao as origemIntegracao',
        'c.business_unit_id as businessUnitId', 'bu.code as businessUnitCodigo', 'bu.name as businessUnitNome',
      )
      .first();

    if (!ciclo) return null;
    if (opts.includeAtivo === false) return ciclo;

    const ativo = await EntitySnapshotService.getAtivoSnapshot(ciclo.ativoId, trx);
    return { ...ciclo, ativo };
  }

  static async getClienteSnapshot(clienteId: number, trx?: any): Promise<Record<string, any> | null> {
    return (await (trx ?? db)('clientes as c')
      .leftJoin('business_units as bu', 'bu.id', 'c.business_unit_id')
      .where('c.id', clienteId)
      .select(
        'c.id as clienteId', 'c.razao_social as clienteRazaoSocial', 'c.nome_fantasia as clienteNomeFantasia',
        'c.cnpj as clienteCnpj', 'c.endereco as clienteEndereco', 'c.codigo_terceiros as clienteCodigoTerceiros',
        'c.status as clienteStatus',
        'c.business_unit_id as businessUnitId', 'bu.code as businessUnitCodigo', 'bu.name as businessUnitNome',
      )
      .first()) ?? null;
  }

  static async getProjetoSnapshot(projetoId: number, trx?: any): Promise<Record<string, any> | null> {
    return (await (trx ?? db)('projetos as p')
      .leftJoin('business_units as bu', 'bu.id', 'p.business_unit_id')
      .where('p.id', projetoId)
      .select(
        'p.id as projetoId', 'p.codigo_projeto as projetoCodigo', 'p.nome_projeto as projetoNome',
        'p.descricao as projetoDescricao', 'p.segmento as projetoSegmento',
        'p.data_inicio as projetoDataInicio', 'p.data_fim as projetoDataFim', 'p.status as projetoStatus',
        'p.business_unit_id as businessUnitId', 'bu.code as businessUnitCodigo', 'bu.name as businessUnitNome',
      )
      .first()) ?? null;
  }

  static async getContratoSnapshot(contratoId: number, trx?: any): Promise<Record<string, any> | null> {
    return (await (trx ?? db)('contratos as co')
      .leftJoin('projetos as p', 'p.id', 'co.projeto_id')
      .leftJoin('business_units as bu', 'bu.id', 'co.business_unit_id')
      .where('co.id', contratoId)
      .select(
        'co.id as contratoId', 'co.numero_contrato as contratoNumero', 'co.tipo as contratoTipo',
        'co.descricao as contratoDescricao', 'co.data_inicio as contratoDataInicio',
        'co.data_fim as contratoDataFim', 'co.status as contratoStatus',
        'co.projeto_id as projetoId', 'p.nome_projeto as projetoNome', 'p.codigo_projeto as projetoCodigo',
        'co.business_unit_id as businessUnitId', 'bu.code as businessUnitCodigo', 'bu.name as businessUnitNome',
      )
      .first()) ?? null;
  }

  static async getLocalidadeSnapshot(localidadeId: number, trx?: any): Promise<Record<string, any> | null> {
    return (await (trx ?? db)('localidades as l')
      .leftJoin('clientes as cl', 'cl.id', 'l.cliente_id')
      .leftJoin('business_units as bu', 'bu.id', 'l.business_unit_id')
      .where('l.id', localidadeId)
      .select(
        'l.id as localidadeId', 'l.codigo_localidade as localidadeCodigo', 'l.nome as localidadeNome',
        'l.tipo_localidade as localidadeTipo', 'l.cnpj_unidade as localidadeCnpjUnidade',
        'l.endereco as localidadeEndereco', 'l.numero as localidadeNumero', 'l.complemento as localidadeComplemento',
        'l.bairro as localidadeBairro', 'l.cidade as localidadeCidade', 'l.estado as localidadeEstado',
        'l.cep as localidadeCep', 'l.responsavel_nome as localidadeResponsavelNome',
        'l.codigo_terceiros as localidadeCodigoTerceiros', 'l.responsavel_email as localidadeResponsavelEmail',
        'l.responsavel_telefone as localidadeResponsavelTelefone', 'l.status as localidadeStatus',
        'l.cliente_id as clienteId', 'cl.razao_social as clienteNome',
        'l.business_unit_id as businessUnitId', 'bu.code as businessUnitCodigo', 'bu.name as businessUnitNome',
      )
      .first()) ?? null;
  }

  static async getFilialSnapshot(filialId: number, trx?: any): Promise<Record<string, any> | null> {
    return (await (trx ?? db)('filiais as f')
      .leftJoin('business_units as bu', 'bu.id', 'f.business_unit_id')
      .where('f.id', filialId)
      .select(
        'f.id as filialId', 'f.codigo as filialCodigo', 'f.nome as filialNome',
        'f.codigo_terceiros as filialCodigoTerceiros', 'f.cnpj as filialCnpj',
        'f.inscricao_estadual as filialInscricaoEstadual', 'f.cidade as filialCidade',
        'f.estado as filialEstado', 'f.status as filialStatus',
        'f.business_unit_id as businessUnitId', 'bu.code as businessUnitCodigo', 'bu.name as businessUnitNome',
      )
      .first()) ?? null;
  }

  static async getFabricanteSnapshot(fabricanteId: number, trx?: any): Promise<Record<string, any> | null> {
    return (await (trx ?? db)('fabricantes as f')
      .leftJoin('business_units as bu', 'bu.id', 'f.business_unit_id')
      .where('f.id', fabricanteId)
      .select(
        'f.id as fabricanteId', 'f.nome as fabricanteNome', 'f.codigo_terceiros as fabricanteCodigoTerceiros',
        'f.status as fabricanteStatus',
        'f.business_unit_id as businessUnitId', 'bu.code as businessUnitCodigo', 'bu.name as businessUnitNome',
      )
      .first()) ?? null;
  }

  static async getTecnologiaSnapshot(tecnologiaId: number, trx?: any): Promise<Record<string, any> | null> {
    return (await (trx ?? db)('tecnologias as t')
      .leftJoin('business_units as bu', 'bu.id', 't.business_unit_id')
      .where('t.id', tecnologiaId)
      .select(
        't.id as tecnologiaId', 't.nome as tecnologiaNome', 't.codigo_terceiros as tecnologiaCodigoTerceiros',
        't.status as tecnologiaStatus',
        't.business_unit_id as businessUnitId', 'bu.code as businessUnitCodigo', 'bu.name as businessUnitNome',
      )
      .first()) ?? null;
  }

  static async getTipoAtivoSnapshot(tipoAtivoId: number, trx?: any): Promise<Record<string, any> | null> {
    return (await (trx ?? db)('tipos_ativo as ta')
      .leftJoin('business_units as bu', 'bu.id', 'ta.business_unit_id')
      .where('ta.id', tipoAtivoId)
      .select(
        'ta.id as tipoAtivoId', 'ta.nome as tipoAtivoNome', 'ta.codigo_terceiros as tipoAtivoCodigoTerceiros',
        'ta.status as tipoAtivoStatus',
        'ta.business_unit_id as businessUnitId', 'bu.code as businessUnitCodigo', 'bu.name as businessUnitNome',
      )
      .first()) ?? null;
  }

  static async getModeloAtivoSnapshot(modeloAtivoId: number, trx?: any): Promise<Record<string, any> | null> {
    return (await (trx ?? db)('modelos_ativo as m')
      .leftJoin('fabricantes as f', 'f.id', 'm.fabricante_id')
      .leftJoin('tecnologias as t', 't.id', 'm.tecnologia_id')
      .leftJoin('tipos_ativo as ta', 'ta.id', 'm.tipo_ativo_id')
      .leftJoin('business_units as bu', 'bu.id', 'm.business_unit_id')
      .where('m.id', modeloAtivoId)
      .select(
        'm.id as modeloAtivoId', 'm.nome as modeloAtivoNome', 'm.part_number as modeloAtivoPartNumber',
        'm.codigo_terceiros as modeloAtivoCodigoTerceiros', 'm.descricao as modeloAtivoDescricao',
        'm.status as modeloAtivoStatus',
        'f.id as fabricanteId', 'f.nome as fabricanteNome',
        't.id as tecnologiaId', 't.nome as tecnologiaNome',
        'ta.id as tipoAtivoId', 'ta.nome as tipoAtivoNome',
        'm.business_unit_id as businessUnitId', 'bu.code as businessUnitCodigo', 'bu.name as businessUnitNome',
      )
      .first()) ?? null;
  }
}
