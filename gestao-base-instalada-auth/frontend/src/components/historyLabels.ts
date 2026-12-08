import type { HistoryResource } from '../services/historyService';
import { statusLabel } from '../utils/statusRegistry';
import { formatCNPJ, formatDate, formatMoney } from '../utils/format';
import { motivoMonitoramentoLabel, statusOperacionalLabel } from '../utils/enumLabels';

// Nome de cada campo no histórico de alterações, por recurso.

const COMUNS = {
  status: 'Situação',
  codigo_terceiros: 'Código de terceiros',
  observacao: 'Observação',
  cidade: 'Cidade',
  estado: 'UF',
  endereco: 'Endereço',
};

/** Campos da criação pela réplica do catálogo (CAT-03): de onde veio a cópia. */
const REPLICA = {
  replica_empresa_origem: 'Empresa de origem da réplica',
  replica_empresa_destino: 'Empresa de destino da réplica',
  replica_origem_id: 'Cadastro de origem',
  replica_de: 'Copiado de',
};

export const HISTORY_FIELD_LABELS: Record<HistoryResource, Record<string, string>> = {
  ativos: {
    ...COMUNS, descricao: 'Descrição', modelo_id: 'Modelo', numero_serie: 'Número de série',
    numero_serie_logico: 'Número de série lógico', patrimonio: 'Patrimônio',
  },
  clientes: {
    // Cliente (loja) no modelo do Novo OE (bloco B06 — CLI-01/CLI-02): endereço em campos, Tipo, Responsável e origem.
    ...COMUNS, razao_social: 'Razão Social', nome_fantasia: 'Nome Fantasia', cnpj: 'CNPJ', codigo_terceiros: 'Código de Terceiros',
    endereco: 'Endereço', numero: 'Número', complemento: 'Complemento', bairro: 'Bairro', uf: 'UF', cep: 'CEP', tipo: 'Tipo',
    responsavel_nome: 'Responsável – Nome', responsavel_email: 'Responsável – E-mail', responsavel_telefone: 'Responsável – Telefone', origem: 'Origem',
    projetoIds: 'Projetos vinculados', contratoIds: 'Contratos vinculados',
    // Conversão das Localidades (bloco B08 — CLI-07): a Localidade de origem do cliente convertido, o cliente pai e a observação.
    codigo_loja_planilha: 'Código da loja na planilha', localidade_origem_id: 'Localidade de origem', localidade_nome: 'Localidade',
    localidade_excluida: 'Localidade excluída', cliente_pai_id: 'Cliente pai', justificativa: 'Justificativa',
    codigo_terceiros_conferido: 'Código de Terceiros conferido',
  },
  contratos: {
    ...COMUNS, numero_contrato: 'Número do contrato', projeto_id: 'Projeto', tipo_contrato: 'Tipo de contrato',
    data_inicio: 'Início', data_fim: 'Fim', contrato_pai_id: 'Contrato principal',
  },
  projetos: {
    // Projeto no modelo do Novo OE (bloco B03): situação e origem, justificativa das ações de situação.
    ...COMUNS, codigo_projeto: 'Código do Projeto', nome_projeto: 'Nome do Projeto', descricao: 'Descrição', segmento: 'Segmento',
    data_inicio: 'Data de Início', data_fim: 'Data de Fim', origem: 'Origem', justificativa: 'Justificativa',
    vinculos_encerrados: 'Vínculos de cliente encerrados', clienteIds: 'Clientes vinculados',
  },
  // Filial no modelo do Novo OE (bloco B02 — FIL-01): os nomes técnicos continuam, a tela fala "Código da Filial no ERP" e "Descrição".
  filiais: {
    ...COMUNS, codigo: 'Código da Filial no ERP', nome: 'Descrição', codigo_terceiros: 'Código de Terceiros', cnpj: 'CNPJ',
    inscricao_estadual: 'Inscrição Estadual', justificativa: 'Justificativa',
  },
  localidades: {
    ...COMUNS, nome: 'Nome', cliente_id: 'Cliente', tipo_localidade: 'Tipo', codigo_localidade: 'Código da localidade',
    cnpj_unidade: 'CNPJ da unidade', numero: 'Número', complemento: 'Complemento', bairro: 'Bairro', cep: 'CEP',
    responsavel_nome: 'Responsável', responsavel_email: 'E-mail do responsável', responsavel_telefone: 'Telefone do responsável',
  },
  'base-instalada': {
    ...COMUNS, status: 'Status', situacao: 'Situação', ativo_id: 'Ativo', cliente_id: 'Cliente', projeto_id: 'Projeto',
    contrato_id: 'Contrato', localidade_id: 'Localidade (legado)', filial_saida_id: 'Filial de saída', justificativa: 'Justificativa',
    status_operacional: 'Status operacional', monitoramento: 'Monitoramento', motivo_monitoramento: 'Motivo sem monitoramento',
    data_inicio: 'Início do ciclo', data_fim: 'Fim do ciclo', nf_saida: 'NF de envio', nf_saida_serie: 'Série da NF de envio',
    data_nf_saida: 'Emissão da NF de envio', chave_acesso_nf_saida: 'Chave de acesso da NF de envio',
    parcela_total: 'Parcelas', parcela_atual: 'Parcela atual', valor_amortizacao: 'Valor da parcela',
    saldo_residual: 'Saldo residual', id_pricing: 'ID Pricing', troca_tecnica: 'Troca técnica',
    ciclo_substituto_id: 'Ciclo substituído', motivo_encerramento: 'Motivo do encerramento',
  },
  empresas: {
    code: 'Código da Empresa', name: 'Nome da Empresa', razao_social: 'Razão Social', cnpj: 'CNPJ', descricao: 'Descrição',
    data_inicio_vigencia: 'Início da vigência', data_fim_vigencia: 'Fim da vigência', administrador_user_id: 'Administrador da Empresa',
    status: 'Situação', acao: 'Ação', justificativa: 'Justificativa',
  },
  // Catálogo de equipamentos (bloco B05): o Código de Terceiros do Modelo é o Código do Produto (CAT-02); justificativa da situação (CAT-01).
  'cadastros/modelos-ativo': {
    ...COMUNS, nome: 'Nome', fabricante_id: 'Fabricante', tecnologia_id: 'Tecnologia de Equipamento', tipo_ativo_id: 'Tipo de Ativo',
    part_number: 'Part Number', codigo_produto: 'Código do Produto', codigo_terceiros: 'Código do Produto', descricao: 'Descrição',
    justificativa: 'Justificativa', ...REPLICA,
  },
  'cadastros/fabricantes': { ...COMUNS, nome: 'Nome', justificativa: 'Justificativa', ...REPLICA },
  'cadastros/tecnologias': { ...COMUNS, nome: 'Nome', justificativa: 'Justificativa', ...REPLICA },
  'cadastros/tipos-ativo': { ...COMUNS, nome: 'Nome', justificativa: 'Justificativa', ...REPLICA },
  // Vínculo de Cliente (bloco B07 — CLI-04/CLI-05): vigência, situação, a marca "Encerrado antes do início" e o encerramento.
  'vinculos-clientes': {
    ...COMUNS, cliente_id: 'Cliente', projeto_id: 'Projeto', contrato_id: 'Contrato', vigencia_inicial: 'Vigência Inicial',
    vigencia_final: 'Vigência Final', encerrado_antes_do_inicio: 'Encerrado antes do início', justificativa: 'Justificativa',
    data_encerramento: 'Data de encerramento', motivo: 'Origem do encerramento',
    origens: 'Vínculos antigos de origem',
  },
};

/** Operação que encerrou o vínculo (trilha do encerramento — bloco B07). */
const VINCULO_MOTIVO_LABEL: Record<string, string> = {
  encerramento_vinculo: 'Ação "Encerrar"',
  inativacao_cliente: 'Inativação do cliente',
  encerramento_projeto: 'Encerramento do Projeto',
  cancelamento_projeto: 'Cancelamento do Projeto',
  // AJ-CTR-01 (bloco B08): o encerramento e o cancelamento do Contrato encerram os vínculos com ele.
  encerramento_contrato: 'Encerramento do Contrato',
  cancelamento_contrato: 'Cancelamento do Contrato',
};

/** "cliente_projetos:12; cliente_contratos:7" (a trilha da conversão — CLI-07) em texto. */
function origensTexto(value: string): string {
  return value.split(';').map(o => o.trim()).filter(Boolean).map(o => {
    const [tabela, id] = o.split(':');
    const nome = tabela === 'cliente_projetos' ? 'Ligação com o Projeto' : tabela === 'cliente_contratos' ? 'Ligação com o Contrato' : tabela;
    return `${nome} #${id}`;
  }).join('; ');
}

const EMPRESA_ACAO_LABEL: Record<string, string> = { BLOQUEAR: 'Bloquear', INATIVAR: 'Inativar', REATIVAR: 'Reativar', ENCERRAR: 'Encerrar' };

/** Formatação própria por recurso (o resto usa o padrão do HistoryTimeline). */
export function historyFormatter(resource: HistoryResource) {
  return (field: string, value: unknown): string | undefined => {
    if (value === null || value === undefined || value === '') return undefined;
    if (field === 'cnpj' || field === 'cnpj_unidade') return formatCNPJ(String(value));
    if (resource === 'base-instalada') {
      if (field === 'status') return statusLabel('ciclo', String(value));
      if (field === 'situacao') return statusLabel('situacao', String(value));
      if (field === 'status_operacional') return statusOperacionalLabel(String(value));
      if (field === 'motivo_monitoramento') return motivoMonitoramentoLabel(String(value));
      if (field === 'valor_amortizacao' || field === 'saldo_residual') return formatMoney(value as number);
    }
    if (resource === 'projetos' && field === 'status') return statusLabel('projeto', String(value));
    if (resource === 'projetos' && field === 'origem') return String(value) === 'INTEGRACAO' ? 'Integração' : String(value) === 'INTERNO' ? 'Interno' : String(value);
    if (resource === 'filiais' && field === 'status') return statusLabel('filial', String(value));
    if (resource === 'empresas' && field === 'status') return statusLabel('empresa', String(value));
    if (resource === 'empresas' && field === 'acao') return EMPRESA_ACAO_LABEL[String(value)] ?? String(value);
    if (resource === 'contratos' && field === 'status') return statusLabel('contrato', String(value));
    if (resource.startsWith('cadastros/') && field === 'status') return statusLabel('cadastro', String(value));
    if (resource === 'clientes' && (field === 'localidade_excluida' || field === 'codigo_terceiros_conferido')) return value === true ? 'Sim' : 'Não';
    if (resource === 'vinculos-clientes') {
      if (field === 'origens') return origensTexto(String(value));
      if (field === 'status') return statusLabel('vinculoCliente', String(value));
      if (field === 'motivo') return VINCULO_MOTIVO_LABEL[String(value)] ?? String(value);
      if (field === 'encerrado_antes_do_inicio') return value === true ? 'Sim' : 'Não';
      if (field === 'vigencia_inicial' || field === 'vigencia_final' || field === 'data_encerramento') return formatDate(String(value));
    }
    return undefined;
  };
}
