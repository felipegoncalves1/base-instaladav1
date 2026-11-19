import db from '../config/db';

export class OperationalValidationError extends Error {
  public readonly code: string;
  public readonly status: number;

  constructor(code: string, message: string, status = 400) {
    super(message);
    this.code = code;
    this.status = status;
  }
}

export class OperationalValidationService {
  public static async validateBusinessUnitActive(businessUnitId: number) {
    const businessUnit = await db('business_units')
      .where({ id: businessUnitId })
      .whereNull('deleted_at')
      .first();

    if (!businessUnit) {
      throw new OperationalValidationError(
        'BUSINESS_UNIT_NOT_ACTIVE',
        'Business Unit não encontrada ou inativa.',
        404
      );
    }

    return businessUnit;
  }

  public static async validateClienteBelongsToBu(clienteId: number, businessUnitId: number) {
    const cliente = await db('clientes')
      .where({
        id: clienteId,
        business_unit_id: businessUnitId,
        status: 'ATIVO'
      })
      .whereNull('deleted_at')
      .first();

    if (!cliente) {
      throw new OperationalValidationError(
        'CLIENTE_NOT_IN_BUSINESS_UNIT',
        'Cliente não encontrado na Business Unit informada ou está inativo.',
        404
      );
    }

    return cliente;
  }

  public static async validateProjetoBelongsToBu(projetoId: number, businessUnitId: number) {
    const projeto = await db('projetos')
      .where({
        id: projetoId,
        business_unit_id: businessUnitId,
        status: 'ATIVO'
      })
      .whereNull('deleted_at')
      .first();

    if (!projeto) {
      throw new OperationalValidationError(
        'PROJETO_NOT_IN_BUSINESS_UNIT',
        'Projeto não encontrado na Business Unit informada ou está inativo.',
        404
      );
    }

    return projeto;
  }

  public static async validateContratoBelongsToBu(contratoId: number, businessUnitId: number) {
    const contrato = await db('contratos')
      .where({
        id: contratoId,
        business_unit_id: businessUnitId,
        status: 'ATIVO'
      })
      .whereNull('deleted_at')
      .first();

    if (!contrato) {
      throw new OperationalValidationError(
        'CONTRATO_NOT_IN_BUSINESS_UNIT',
        'Contrato não encontrado na Business Unit informada ou está inativo.',
        404
      );
    }

    return contrato;
  }

  public static async validateContratoBelongsToProjeto(
    contratoId: number,
    projetoId: number,
    businessUnitId: number
  ) {
    const contrato = await db('contratos')
      .where({
        id: contratoId,
        projeto_id: projetoId,
        business_unit_id: businessUnitId,
        status: 'ATIVO'
      })
      .whereNull('deleted_at')
      .first();

    if (!contrato) {
      throw new OperationalValidationError(
        'CONTRATO_NOT_IN_PROJECT',
        'Contrato não pertence ao projeto informado na mesma Business Unit.',
        404
      );
    }

    return contrato;
  }

  public static async validateClienteProjetoLink(
    clienteId: number,
    projetoId: number,
    businessUnitId: number
  ) {
    const link = await db('cliente_projetos')
      .where({
        cliente_id: clienteId,
        projeto_id: projetoId,
        business_unit_id: businessUnitId,
        ativo: true
      })
      .whereNull('deleted_at')
      .first();

    if (!link) {
      throw new OperationalValidationError(
        'CLIENTE_PROJETO_LINK_NOT_FOUND',
        'Cliente não está vinculado ao projeto informado nesta Business Unit.',
        404
      );
    }

    return link;
  }

  public static async validateClienteContratoLink(
    clienteId: number,
    contratoId: number,
    businessUnitId: number
  ) {
    const link = await db('cliente_contratos')
      .where({
        cliente_id: clienteId,
        contrato_id: contratoId,
        business_unit_id: businessUnitId,
        ativo: true
      })
      .whereNull('deleted_at')
      .first();

    if (!link) {
      throw new OperationalValidationError(
        'CLIENTE_CONTRATO_LINK_NOT_FOUND',
        'Cliente não está vinculado ao contrato informado nesta Business Unit.',
        404
      );
    }

    return link;
  }

  public static async validateAtivoBelongsToBu(ativoId: number, businessUnitId: number) {
    const ativo = await db('ativos')
      .where({
        id: ativoId,
        business_unit_id: businessUnitId,
        status: 'ATIVO'
      })
      .whereNull('deleted_at')
      .first();

    if (!ativo) {
      throw new OperationalValidationError(
        'ATIVO_NOT_IN_BUSINESS_UNIT',
        'Ativo não encontrado na Business Unit informada ou está inativo.',
        404
      );
    }

    return ativo;
  }

  public static async validateNoActiveCycleForAtivo(ativoId: number) {
    const activeCycle = await db('base_instalada_ciclos')
      .where({
        ativo_id: ativoId,
        situacao: 'ATIVO'
      })
      .whereNull('deleted_at')
      .first();

    if (activeCycle) {
      throw new OperationalValidationError(
        'ATIVO_HAS_ACTIVE_CYCLE',
        'O ativo já possui um ciclo operacional ativo.',
        409
      );
    }

    return true;
  }
}
