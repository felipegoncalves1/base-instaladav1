'use strict';
// seed_demo.js
// 1. Limpa todos os dados operacionais das 3 BUs (mantém users, roles, BUs, permissões)
// 2. Cria catálogo completo (fabricantes, tecnologias, tipos, modelos)
// 3. Cria 6 projetos completos com clientes, localidades, contratos, ativos e ciclos com histórico
//
// Uso:
//   node scripts/seed_demo.js --dry-run
//   node scripts/seed_demo.js

const mysql = require('mysql2/promise');
const DRY   = process.argv.includes('--dry-run');
const NOW   = new Date().toISOString().slice(0, 19).replace('T', ' ');

const DB = {
  host: '10.10.10.166', port: 3306, user: 'admin',
  password: '3Us0u4l3nd4@', database: 'base_instalada_auth', charset: 'utf8mb4',
};

const BU_IDS  = [7234, 7235, 7236]; // ALMAQ, COPYLINK, TECNOSET
const CHANGED_BY = 2461; // felipe.carvalho@techub.com.br

// ─── Ciclo code counter ────────────────────────────────────────────────────────
let cicloCounter = 0;
function nextCicloCode(year) {
  cicloCounter++;
  return `BI-${year}-${String(cicloCounter).padStart(6, '0')}`;
}

// ─── Date helpers ─────────────────────────────────────────────────────────────
function addDays(d, n) {
  const dt = new Date(d);
  dt.setDate(dt.getDate() + n);
  return dt.toISOString().slice(0, 10);
}
function addMonths(d, n) {
  const dt = new Date(d);
  dt.setMonth(dt.getMonth() + n);
  return dt.toISOString().slice(0, 10);
}

// ─── Catalog definitions ──────────────────────────────────────────────────────

const FAB = [
  { nome: 'KYOCERA',  cod: 'FAB-KYO' },
  { nome: 'LEXMARK',  cod: 'FAB-LXK' },
  { nome: 'XEROX',    cod: 'FAB-XRX' },
  { nome: 'HP',       cod: 'FAB-HP'  },
  { nome: 'RICOH',    cod: 'FAB-RCH' },
  { nome: 'BROTHER',  cod: 'FAB-BTH' },
  { nome: 'FUJITSU',  cod: 'FAB-FJS' },
];

const TEC = [
  { nome: 'Laser Mono',  cod: 'TEC-LSM' },
  { nome: 'Laser Color', cod: 'TEC-LSC' },
  { nome: 'Scanner',     cod: 'TEC-SCN' },
  { nome: 'Plotter',     cod: 'TEC-PLT' },
  { nome: 'Inkjet',      cod: 'TEC-INK' },
];

const TIPO = [
  { nome: 'MULTIFUNCIONAL', cod: 'TIPO-MFP' },
  { nome: 'IMPRESSORA',     cod: 'TIPO-IMP' },
  { nome: 'SCANNER',        cod: 'TIPO-SCN' },
  { nome: 'PLOTTER',        cod: 'TIPO-PLT' },
];

const MODELOS = [
  { cod: 'KYO-M4125IDN',   nome: 'KYOCERA ECOSYS M4125idn',  fab: 'KYOCERA', tec: 'Laser Mono',  tipo: 'MULTIFUNCIONAL', part: 'M4125IDN'   },
  { cod: 'KYO-P3145DN',    nome: 'KYOCERA ECOSYS P3145dn',   fab: 'KYOCERA', tec: 'Laser Mono',  tipo: 'IMPRESSORA',     part: 'P3145DN'    },
  { cod: 'KYO-TK3554CI',   nome: 'KYOCERA TASKalfa 3554ci',  fab: 'KYOCERA', tec: 'Laser Color', tipo: 'MULTIFUNCIONAL', part: 'TK3554CI'   },
  { cod: 'KYO-M2135DN',    nome: 'KYOCERA ECOSYS M2135dn',   fab: 'KYOCERA', tec: 'Laser Mono',  tipo: 'MULTIFUNCIONAL', part: 'M2135DN'    },
  { cod: 'LXK-MX522ADHE',  nome: 'LEXMARK MX522adhe',        fab: 'LEXMARK', tec: 'Laser Mono',  tipo: 'MULTIFUNCIONAL', part: 'MX522ADHE'  },
  { cod: 'LXK-CS727DE',    nome: 'LEXMARK CS727de',           fab: 'LEXMARK', tec: 'Laser Color', tipo: 'IMPRESSORA',     part: 'CS727DE'    },
  { cod: 'LXK-MX822ADXE',  nome: 'LEXMARK MX822adxe',        fab: 'LEXMARK', tec: 'Laser Mono',  tipo: 'MULTIFUNCIONAL', part: 'MX822ADXE'  },
  { cod: 'XRX-WC5845',     nome: 'XEROX WorkCentre 5845',    fab: 'XEROX',   tec: 'Laser Mono',  tipo: 'MULTIFUNCIONAL', part: 'WC5845'     },
  { cod: 'XRX-VLC7020',    nome: 'XEROX VersaLink C7020',    fab: 'XEROX',   tec: 'Laser Color', tipo: 'MULTIFUNCIONAL', part: 'VLC7020'    },
  { cod: 'HP-M404N',       nome: 'HP LaserJet Pro M404n',    fab: 'HP',      tec: 'Laser Mono',  tipo: 'IMPRESSORA',     part: 'M404N'      },
  { cod: 'HP-DJT230',      nome: 'HP DesignJet T230',        fab: 'HP',      tec: 'Inkjet',      tipo: 'PLOTTER',        part: 'DJT230'     },
  { cod: 'HP-E55040',      nome: 'HP Color LaserJet E55040', fab: 'HP',      tec: 'Laser Color', tipo: 'MULTIFUNCIONAL', part: 'E55040'     },
  { cod: 'RCH-MPC3004',    nome: 'RICOH MP C3004',           fab: 'RICOH',   tec: 'Laser Color', tipo: 'MULTIFUNCIONAL', part: 'MPC3004'    },
  { cod: 'RCH-MP2501SP',   nome: 'RICOH MP 2501SP',          fab: 'RICOH',   tec: 'Laser Mono',  tipo: 'MULTIFUNCIONAL', part: 'MP2501SP'   },
  { cod: 'BTH-DCPL5652DN', nome: 'BROTHER DCP-L5652DN',      fab: 'BROTHER', tec: 'Laser Mono',  tipo: 'MULTIFUNCIONAL', part: 'DCPL5652DN' },
  { cod: 'FJS-FI7300NX',   nome: 'FUJITSU fi-7300NX',        fab: 'FUJITSU', tec: 'Scanner',     tipo: 'SCANNER',        part: 'FI7300NX'   },
];

// ─── Project Specifications ───────────────────────────────────────────────────

const SPECS = [
  {
    buId: 7236, buTag: 'TECNOSET',
    cliente: {
      razaoSocial: 'GRUPO O BOTICÁRIO COMÉRCIO DE COSMÉTICOS LTDA',
      nomeFantasia: 'GRUPO BOTICÁRIO',
      cnpj: '22441786000107',
      endereco: 'Rua Almirante Tamandaré, 675 - Campo Comprido, Curitiba - PR, 80430-240',
      codigoTerceiros: 'CL-BOT-001',
    },
    projeto: {
      codigo: 'PROJ-TEC-001',
      nome: 'OUTSOURCING KYOCERA - GRUPO BOTICÁRIO',
      descricao: 'Contrato de outsourcing de impressão para todas as unidades do Grupo Boticário. Inclui fornecimento de equipamentos KYOCERA e LEXMARK, suporte on-site e gestão de suprimentos.',
      segmento: 'Varejo / Cosméticos',
      dataInicio: '2023-03-01', dataFim: '2026-02-28',
    },
    contratos: [
      { numero: 'CTR-TEC-2023-001', tipo: 'CONTRATO', descricao: 'Contrato principal de outsourcing - Grupo Boticário. 60 equipamentos. Vigência 36 meses.', dataInicio: '2023-03-01', dataFim: '2026-02-28' },
      { numero: 'CTR-TEC-2024-001A', tipo: 'ADITIVO', descricao: 'Aditivo 01 - Expansão para 15 novas unidades em 2024. Inclusão de impressoras coloridas.', dataInicio: '2024-01-01', dataFim: '2026-02-28' },
    ],
    localidades: [
      { cod: 'BOT-MTZ', nome: 'Matriz Curitiba', tipo: 'MATRIZ', cnpj: '22441786000107', end: 'Rua Almirante Tamandaré, 675', cidade: 'Curitiba', uf: 'PR', cep: '80430240', resp: 'Ana Paula Ferreira', email: 'ti.matriz@boticario.com.br' },
      { cod: 'BOT-SP1', nome: 'Loja Paulista - SP', tipo: 'LOJA', cnpj: '22441786002081', end: 'Av. Paulista, 1811', cidade: 'São Paulo', uf: 'SP', cep: '01311200', resp: 'Carlos Mendes', email: 'ti.sp01@boticario.com.br' },
      { cod: 'BOT-RJ1', nome: 'Loja Barra da Tijuca - RJ', tipo: 'LOJA', cnpj: '22441786003062', end: 'Av. das Américas, 4666', cidade: 'Rio de Janeiro', uf: 'RJ', cep: '22640102', resp: 'Patricia Lima', email: 'ti.rj01@boticario.com.br' },
      { cod: 'BOT-BH1', nome: 'Loja Savassi - BH', tipo: 'LOJA', cnpj: '22441786004043', end: 'Av. Contorno, 4520', cidade: 'Belo Horizonte', uf: 'MG', cep: '30110090', resp: 'Roberto Alves', email: 'ti.bh01@boticario.com.br' },
      { cod: 'BOT-CDR', nome: 'Centro de Distribuição PR', tipo: 'CD', cnpj: '22441786005024', end: 'Rod. BR-116, km 98', cidade: 'São José dos Pinhais', uf: 'PR', cep: '83005010', resp: 'Marcos Costa', email: 'logistica.cd@boticario.com.br' },
    ],
    ativosDist: [
      { modelCod: 'KYO-M4125IDN', count: 18, prefix: 'KYC4125', status: 'ATIVO', multi: 2 },
      { modelCod: 'KYO-P3145DN',  count: 12, prefix: 'KYC3145', status: 'ATIVO', multi: 1 },
      { modelCod: 'KYO-TK3554CI', count: 8,  prefix: 'KYC3554', status: 'EM_PROCESSO_DEVOLUCAO', multi: 0 },
      { modelCod: 'LXK-MX522ADHE', count: 10, prefix: 'LXM522', status: 'ATIVO', multi: 2 },
      { modelCod: 'LXK-CS727DE',  count: 5,  prefix: 'LXC727', status: 'EM_IMPLANTACAO', multi: 0 },
      { modelCod: 'KYO-M4125IDN', count: 7,  prefix: 'KYC4125B', status: 'PENDENTE', multi: 0 },
    ],
    patrimonioBase: 10000,
    periodoInicio: '2023-03-15',
  },

  {
    buId: 7236, buTag: 'TECNOSET',
    cliente: {
      razaoSocial: 'RENAULT DO BRASIL S.A.',
      nomeFantasia: 'RENAULT',
      cnpj: '02352497000105',
      endereco: 'Av. Renault, 1 - Campos Elíseos, São José dos Pinhais - PR, 83050-000',
      codigoTerceiros: 'CL-REN-001',
    },
    projeto: {
      codigo: 'PROJ-TEC-002',
      nome: 'GESTÃO DE IMPRESSÃO LEXMARK - RENAULT DO BRASIL',
      descricao: 'Projeto de gestão e monitoramento centralizado de impressão para a planta industrial da Renault em São José dos Pinhais. Engloba equipamentos LEXMARK de alta velocidade e gestão de suprimentos.',
      segmento: 'Indústria Automotiva',
      dataInicio: '2024-01-15', dataFim: '2027-01-14',
    },
    contratos: [
      { numero: 'CTR-TEC-2024-002', tipo: 'CONTRATO', descricao: 'Contrato de gestão de impressão industrial - Renault do Brasil. 55 equipamentos LEXMARK. Vigência 36 meses.', dataInicio: '2024-01-15', dataFim: '2027-01-14' },
    ],
    localidades: [
      { cod: 'REN-PLT', nome: 'Planta Industrial SJP', tipo: 'UNIDADE', cnpj: '02352497000105', end: 'Av. Renault, 1', cidade: 'São José dos Pinhais', uf: 'PR', cep: '83050000', resp: 'Gustavo Henrique Leite', email: 'infra.ti@renault.com.br' },
      { cod: 'REN-ADM', nome: 'Torre Administrativa', tipo: 'ESCRITORIO', cnpj: '02352497000105', end: 'Av. Renault, 1 - Bloco Adm', cidade: 'São José dos Pinhais', uf: 'PR', cep: '83050001', resp: 'Sandra Vieira', email: 'ti.admin@renault.com.br' },
      { cod: 'REN-ENG', nome: 'Centro de Engenharia', tipo: 'ESCRITORIO', cnpj: '02352497000360', end: 'Av. Renault, 1 - Bloco Eng', cidade: 'São José dos Pinhais', uf: 'PR', cep: '83050002', resp: 'Fábio Rocha', email: 'ti.eng@renault.com.br' },
      { cod: 'REN-LOG', nome: 'Centro Logístico', tipo: 'CD', cnpj: '02352497000441', end: 'Av. Renault, 50 - Galpão Logístico', cidade: 'São José dos Pinhais', uf: 'PR', cep: '83050050', resp: 'Rodrigo Souza', email: 'logistica@renault.com.br' },
    ],
    ativosDist: [
      { modelCod: 'LXK-MX822ADXE', count: 22, prefix: 'LXM822', status: 'ATIVO', multi: 3 },
      { modelCod: 'LXK-MX522ADHE', count: 15, prefix: 'LXM522R', status: 'ATIVO', multi: 2 },
      { modelCod: 'LXK-CS727DE',   count: 10, prefix: 'LXC727R', status: 'EM_IMPLANTACAO', multi: 0 },
      { modelCod: 'KYO-P3145DN',   count: 8,  prefix: 'KYP314R', status: 'PENDENTE', multi: 0 },
    ],
    patrimonioBase: 20000,
    periodoInicio: '2024-01-20',
  },

  {
    buId: 7235, buTag: 'COPYLINK',
    cliente: {
      razaoSocial: 'HOSPITAL DAS CLÍNICAS DA FACULDADE DE MEDICINA DA USP',
      nomeFantasia: 'HC-FMUSP',
      cnpj: '60979457000100',
      endereco: 'Av. Dr. Enéas de Carvalho Aguiar, 255 - Cerqueira César, São Paulo - SP, 05403-000',
      codigoTerceiros: 'CL-HCL-001',
    },
    projeto: {
      codigo: 'PROJ-CPL-001',
      nome: 'OUTSOURCING XEROX - HOSPITAL DAS CLÍNICAS FMUSP',
      descricao: 'Outsourcing de impressão hospitalar para o complexo HC-FMUSP. Equipamentos XEROX com configuração de alta disponibilidade, suporte 24/7 e gestão documental integrada.',
      segmento: 'Saúde / Hospitalar',
      dataInicio: '2023-06-01', dataFim: '2026-05-31',
    },
    contratos: [
      { numero: 'CTR-CPL-2023-001', tipo: 'CONTRATO', descricao: 'Contrato de outsourcing hospitalar XEROX - HC-FMUSP. SLA 4h on-site. 50 equipamentos.', dataInicio: '2023-06-01', dataFim: '2026-05-31' },
      { numero: 'CTR-CPL-2024-001A', tipo: 'ADITIVO', descricao: 'Aditivo 01 - Inclusão de equipamentos coloridos para o Centro de Diagnóstico por Imagem.', dataInicio: '2024-03-01', dataFim: '2026-05-31' },
    ],
    localidades: [
      { cod: 'HC-MAIN', nome: 'Instituto Central - HC', tipo: 'UNIDADE', cnpj: '60979457000100', end: 'Av. Dr. Enéas de Carvalho Aguiar, 255', cidade: 'São Paulo', uf: 'SP', cep: '05403000', resp: 'Dr. Marcelo Pinheiro', email: 'ti@hc.fm.usp.br' },
      { cod: 'HC-INCR', nome: 'INCOR - Instituto do Coração', tipo: 'UNIDADE', cnpj: '60979457000281', end: 'Av. Dr. Enéas de Carvalho Aguiar, 44', cidade: 'São Paulo', uf: 'SP', cep: '05403904', resp: 'Simone Batista', email: 'ti.incor@hc.fm.usp.br' },
      { cod: 'HC-ADM', nome: 'Administração Central', tipo: 'ESCRITORIO', cnpj: '60979457000100', end: 'Av. Dr. Enéas de Carvalho Aguiar, 155', cidade: 'São Paulo', uf: 'SP', cep: '05403001', resp: 'Leandro Matos', email: 'administracao@hc.fm.usp.br' },
    ],
    ativosDist: [
      { modelCod: 'XRX-WC5845',   count: 20, prefix: 'XRW584', status: 'ATIVO', multi: 2 },
      { modelCod: 'XRX-VLC7020',  count: 12, prefix: 'XRV702', status: 'ATIVO', multi: 0 },
      { modelCod: 'XRX-WC5845',   count: 8,  prefix: 'XRW584B', status: 'EM_IMPLANTACAO', multi: 0 },
      { modelCod: 'XRX-VLC7020',  count: 5,  prefix: 'XRV702B', status: 'PENDENTE', multi: 0 },
      { modelCod: 'XRX-WC5845',   count: 5,  prefix: 'XRW584C', status: 'EM_PROCESSO_DEVOLUCAO', multi: 0 },
    ],
    patrimonioBase: 30000,
    periodoInicio: '2023-06-15',
  },

  {
    buId: 7235, buTag: 'COPYLINK',
    cliente: {
      razaoSocial: 'BANCO BRADESCO S.A.',
      nomeFantasia: 'BRADESCO',
      cnpj: '60746948000112',
      endereco: 'Cidade de Deus, s/n - Vila Yara, Osasco - SP, 06029-900',
      codigoTerceiros: 'CL-BRD-001',
    },
    projeto: {
      codigo: 'PROJ-CPL-002',
      nome: 'OUTSOURCING RICOH - BANCO BRADESCO',
      descricao: 'Contrato corporativo de outsourcing de impressão para agências bancárias do Bradesco na região Sudeste. Equipamentos RICOH com monitoramento remoto e reposição automática de suprimentos.',
      segmento: 'Setor Bancário / Financeiro',
      dataInicio: '2022-09-01', dataFim: '2025-08-31',
    },
    contratos: [
      { numero: 'CTR-CPL-2022-003', tipo: 'CONTRATO', descricao: 'Contrato corporativo RICOH - Bradesco Sudeste. 65 agências. Reposição automática de suprimentos.', dataInicio: '2022-09-01', dataFim: '2025-08-31' },
      { numero: 'CTR-CPL-2023-003A', tipo: 'ADITIVO', descricao: 'Aditivo 01/2023 - Renovação antecipada e expansão para mais 10 agências.', dataInicio: '2023-09-01', dataFim: '2025-08-31' },
    ],
    localidades: [
      { cod: 'BRD-SP-AGN1', nome: 'Agência Paulista 1811', tipo: 'FILIAL', cnpj: '60746948003204', end: 'Av. Paulista, 1811', cidade: 'São Paulo', uf: 'SP', cep: '01311200', resp: 'Tiago Ferreira', email: 'sup.ti.agn1811@bradesco.com.br' },
      { cod: 'BRD-SP-AGN2', nome: 'Agência Pinheiros', tipo: 'FILIAL', cnpj: '60746948004388', end: 'Rua dos Pinheiros, 380', cidade: 'São Paulo', uf: 'SP', cep: '05422001', resp: 'Daniela Cruz', email: 'sup.ti.pinheiros@bradesco.com.br' },
      { cod: 'BRD-RJ-AGN1', nome: 'Agência Copacabana', tipo: 'FILIAL', cnpj: '60746948006156', end: 'Av. N. S. de Copacabana, 749', cidade: 'Rio de Janeiro', uf: 'RJ', cep: '22050003', resp: 'Eduardo Neves', email: 'sup.ti.copa@bradesco.com.br' },
      { cod: 'BRD-RJ-AGN2', nome: 'Agência Ipanema', tipo: 'FILIAL', cnpj: '60746948007047', end: 'R. Visconde de Pirajá, 351', cidade: 'Rio de Janeiro', uf: 'RJ', cep: '22410003', resp: 'Luana Amaral', email: 'sup.ti.ipanema@bradesco.com.br' },
      { cod: 'BRD-BH-AGN1', nome: 'Agência Savassi BH', tipo: 'FILIAL', cnpj: '60746948009529', end: 'Av. Contorno, 4520 - Savassi', cidade: 'Belo Horizonte', uf: 'MG', cep: '30110090', resp: 'Fabiana Reis', email: 'sup.ti.savassi@bradesco.com.br' },
      { cod: 'BRD-CTB-AGN', nome: 'Agência Batel - Curitiba', tipo: 'FILIAL', cnpj: '60746948011304', end: 'Rua Bispo Dom José, 2800 - Batel', cidade: 'Curitiba', uf: 'PR', cep: '80440080', resp: 'Henrique Dias', email: 'sup.ti.batel@bradesco.com.br' },
    ],
    ativosDist: [
      { modelCod: 'RCH-MPC3004',  count: 25, prefix: 'RCH304', status: 'ATIVO', multi: 3 },
      { modelCod: 'RCH-MP2501SP', count: 20, prefix: 'RCH251', status: 'ATIVO', multi: 3 },
      { modelCod: 'XRX-WC5845',   count: 10, prefix: 'XRW58B', status: 'EM_PROCESSO_DEVOLUCAO', multi: 0 },
      { modelCod: 'RCH-MPC3004',  count: 7,  prefix: 'RCH304B', status: 'EM_IMPLANTACAO', multi: 0 },
      { modelCod: 'RCH-MP2501SP', count: 3,  prefix: 'RCH251B', status: 'PENDENTE', multi: 0 },
    ],
    patrimonioBase: 40000,
    periodoInicio: '2022-09-10',
  },

  {
    buId: 7234, buTag: 'ALMAQ',
    cliente: {
      razaoSocial: 'EMBRAER S.A.',
      nomeFantasia: 'EMBRAER',
      cnpj: '07689002000189',
      endereco: 'Av. Brigadeiro Faria Lima, 2170 - Putim, São José dos Campos - SP, 12227-901',
      codigoTerceiros: 'CL-EMB-001',
    },
    projeto: {
      codigo: 'PROJ-ALM-001',
      nome: 'OUTSOURCING HP INDUSTRIAL - EMBRAER',
      descricao: 'Outsourcing de impressão industrial para as unidades de engenharia e produção da Embraer. Plotter HP para projetos técnicos e impressoras de alta velocidade para documentação industrial.',
      segmento: 'Indústria Aeronáutica',
      dataInicio: '2022-06-01', dataFim: '2025-05-31',
    },
    contratos: [
      { numero: 'CTR-ALM-2022-001', tipo: 'CONTRATO', descricao: 'Contrato industrial HP - Embraer. 70 equipamentos. Inclui plotters e impressoras de alta produção.', dataInicio: '2022-06-01', dataFim: '2025-05-31' },
      { numero: 'CTR-ALM-2023-001A', tipo: 'ADITIVO', descricao: 'Aditivo de renovação e substituição de 8 equipamentos de scanner de alta performance.', dataInicio: '2023-01-01', dataFim: '2025-05-31' },
    ],
    localidades: [
      { cod: 'EMB-ENG', nome: 'Centro de Engenharia - SJC', tipo: 'UNIDADE', cnpj: '07689002000189', end: 'Av. Brigadeiro Faria Lima, 2170', cidade: 'São José dos Campos', uf: 'SP', cep: '12227901', resp: 'Alceu Rodrigues', email: 'ti.engenharia@embraer.com.br' },
      { cod: 'EMB-PRD', nome: 'Centro de Produção', tipo: 'UNIDADE', cnpj: '07689002000510', end: 'Av. Brigadeiro Faria Lima, 2170 - Prod', cidade: 'São José dos Campos', uf: 'SP', cep: '12227902', resp: 'Vera Magalhães', email: 'ti.producao@embraer.com.br' },
      { cod: 'EMB-ADM', nome: 'Torre Administrativa', tipo: 'ESCRITORIO', cnpj: '07689002000189', end: 'Av. Brigadeiro Faria Lima, 2170 - Torre A', cidade: 'São José dos Campos', uf: 'SP', cep: '12227903', resp: 'Cristiano Tavares', email: 'ti.adm@embraer.com.br' },
      { cod: 'EMB-HNG', nome: 'Hangar de Montagem', tipo: 'UNIDADE', cnpj: '07689002000680', end: 'Av. Brigadeiro Faria Lima, 2500 - Hangar', cidade: 'São José dos Campos', uf: 'SP', cep: '12227950', resp: 'Alexandre Borges', email: 'ti.hangar@embraer.com.br' },
    ],
    ativosDist: [
      { modelCod: 'HP-E55040',   count: 28, prefix: 'HPE550', status: 'ATIVO', multi: 4 },
      { modelCod: 'HP-M404N',    count: 20, prefix: 'HPM404', status: 'ATIVO', multi: 3 },
      { modelCod: 'HP-DJT230',   count: 8,  prefix: 'HPDJT', status: 'ATIVO', multi: 0 },
      { modelCod: 'FJS-FI7300NX', count: 6, prefix: 'FJSFI7', status: 'EM_PROCESSO_DEVOLUCAO', multi: 0 },
      { modelCod: 'HP-E55040',   count: 5,  prefix: 'HPE550B', status: 'EM_IMPLANTACAO', multi: 0 },
      { modelCod: 'HP-M404N',    count: 3,  prefix: 'HPM404B', status: 'PENDENTE', multi: 0 },
    ],
    patrimonioBase: 50000,
    periodoInicio: '2022-06-15',
  },

  {
    buId: 7234, buTag: 'ALMAQ',
    cliente: {
      razaoSocial: 'PETRÓLEO BRASILEIRO S.A. - PETROBRAS',
      nomeFantasia: 'PETROBRAS',
      cnpj: '33000167000101',
      endereco: 'Av. República do Chile, 65 - Centro, Rio de Janeiro - RJ, 20031-912',
      codigoTerceiros: 'CL-PTB-001',
    },
    projeto: {
      codigo: 'PROJ-ALM-002',
      nome: 'GESTÃO DE IMPRESSÃO BROTHER - PETROBRAS',
      descricao: 'Gestão de impressão para unidades administrativas da Petrobras. Equipamentos BROTHER e RICOH para impressão corporativa e documentação de projetos de petróleo e gás.',
      segmento: 'Energia / Petróleo e Gás',
      dataInicio: '2023-10-01', dataFim: '2026-09-30',
    },
    contratos: [
      { numero: 'CTR-ALM-2023-002', tipo: 'CONTRATO', descricao: 'Contrato de gestão de impressão corporativa Petrobras. 52 equipamentos BROTHER e RICOH.', dataInicio: '2023-10-01', dataFim: '2026-09-30' },
    ],
    localidades: [
      { cod: 'PTB-RJ-HQ', nome: 'Sede Rio de Janeiro', tipo: 'MATRIZ', cnpj: '33000167000101', end: 'Av. República do Chile, 65', cidade: 'Rio de Janeiro', uf: 'RJ', cep: '20031912', resp: 'Carmem Lúcia Barbosa', email: 'ti.sede@petrobras.com.br' },
      { cod: 'PTB-RJ-CE', nome: 'Centro de Exploração - CENPES', tipo: 'UNIDADE', cnpj: '33000167001090', end: 'Av. Horácio de Macedo, 950 - Ilha do Fundão', cidade: 'Rio de Janeiro', uf: 'RJ', cep: '21941915', resp: 'Dr. Antônio Bastos', email: 'ti.cenpes@petrobras.com.br' },
      { cod: 'PTB-SP-ESC', nome: 'Escritório São Paulo', tipo: 'ESCRITORIO', cnpj: '33000167003074', end: 'Av. Brigadeiro Faria Lima, 3600', cidade: 'São Paulo', uf: 'SP', cep: '04538132', resp: 'Silvio Guimarães', email: 'ti.sao.paulo@petrobras.com.br' },
      { cod: 'PTB-BA-UNS', nome: 'Unidade de Negócio Bahia', tipo: 'UNIDADE', cnpj: '33000167006015', end: 'Av. Antônio Carlos Magalhães, 3244', cidade: 'Salvador', uf: 'BA', cep: '41825000', resp: 'Kátia Souza', email: 'ti.bahia@petrobras.com.br' },
      { cod: 'PTB-RS-SUL', nome: 'Refinaria Riograndense', tipo: 'UNIDADE', cnpj: '33000167009750', end: 'Av. Presidente Vargas, 3131', cidade: 'Rio Grande', uf: 'RS', cep: '96200360', resp: 'João Menezes', email: 'ti.refinaria.sul@petrobras.com.br' },
    ],
    ativosDist: [
      { modelCod: 'BTH-DCPL5652DN', count: 22, prefix: 'BTHDCP', status: 'ATIVO', multi: 2 },
      { modelCod: 'RCH-MPC3004',    count: 15, prefix: 'RCHP30', status: 'ATIVO', multi: 2 },
      { modelCod: 'HP-M404N',       count: 7,  prefix: 'HPMP40', status: 'EM_PROCESSO_DEVOLUCAO', multi: 0 },
      { modelCod: 'BTH-DCPL5652DN', count: 5,  prefix: 'BTHDC2', status: 'EM_IMPLANTACAO', multi: 0 },
      { modelCod: 'RCH-MP2501SP',   count: 3,  prefix: 'RCH251P', status: 'PENDENTE', multi: 0 },
    ],
    patrimonioBase: 60000,
    periodoInicio: '2023-10-10',
  },
];

// ─── Observações realistas por status ─────────────────────────────────────────
const OBS_BY_STATUS = {
  PENDENTE: [
    'Equipamento recebido no armazém. Aguardando agendamento de instalação com o cliente.',
    'Ativo em estoque aguardando logística para o site do cliente. NF de saída em elaboração.',
    'Equipamento novo recebido do fabricante. Pendente configuração inicial e envio ao cliente.',
  ],
  EM_IMPLANTACAO: [
    'Equipamento entregue no site do cliente. Aguardando instalação de rede pelo setor de TI do cliente.',
    'Técnico realizou entrega. Instalação parcial concluída. Pendente integração com servidor de impressão.',
    'Equipamento instalado fisicamente. Aguardando credenciais do servidor LDAP do cliente para finalizar configuração.',
  ],
  ATIVO: [
    'Equipamento em plena operação. Monitoramento ativo. Última manutenção preventiva realizada conforme planejado.',
    'Operando normalmente. Contadores atualizados em último relatório mensal. Suprimentos em nível adequado.',
    'Equipamento sem ocorrências no período. Performance dentro do SLA contratado.',
  ],
  EM_PROCESSO_DEVOLUCAO: [
    'Solicitação de devolução recebida pelo cliente. Agendamento de retirada em andamento com a equipe logística.',
    'Cliente solicitou encerramento parcial do contrato. Equipamento aguardando retirada na unidade indicada.',
    'Processo de devolução iniciado. Técnico realizou checklist do equipamento. Retirada agendada para próxima semana.',
  ],
  DEVOLVIDO: [
    'Equipamento retirado e recebido no almoxarifado. Laudo técnico emitido. Equipamento em processo de triagem para reutilização.',
    'Devolução concluída. Equipamento recebido, testado e aprovado para novo ciclo de uso.',
    'Devolução realizada conforme protocolo. Equipamento limpo, testado e disponível para realocação.',
  ],
};

function getObs(status) {
  const arr = OBS_BY_STATUS[status] || OBS_BY_STATUS['ATIVO'];
  return arr[Math.floor(Math.random() * arr.length)];
}

// ─── Helpers DB ───────────────────────────────────────────────────────────────
function pad(n, w) { return String(n).padStart(w, '0'); }

async function ins(conn, table, data) {
  if (DRY) return Math.floor(Math.random() * 999999) + 1;
  const keys  = Object.keys(data);
  const vals  = Object.values(data);
  const marks = keys.map(() => '?').join(',');
  const sql   = `INSERT INTO \`${table}\` (${keys.map(k=>'`'+k+'`').join(',')}) VALUES (${marks})`;
  const [res] = await conn.execute(sql, vals);
  return res.insertId;
}

async function softDeleteAll(conn, table, buIds) {
  const marks = buIds.map(() => '?').join(',');
  const [r] = await conn.execute(
    `UPDATE \`${table}\` SET deleted_at = ? WHERE business_unit_id IN (${marks}) AND deleted_at IS NULL`,
    [NOW, ...buIds]
  );
  return r.affectedRows;
}

// ─── Build catalog for a BU ───────────────────────────────────────────────────
async function buildCatalog(conn, buId) {
  const fabMap  = new Map(); // nome → id
  const tecMap  = new Map();
  const tipoMap = new Map();
  const modMap  = new Map(); // cod → id

  for (const f of FAB) {
    const id = await ins(conn, 'fabricantes', { business_unit_id: buId, nome: f.nome, codigo_terceiros: f.cod, status: 'ATIVO' });
    fabMap.set(f.nome, id);
  }
  for (const t of TEC) {
    const id = await ins(conn, 'tecnologias', { business_unit_id: buId, nome: t.nome, codigo_terceiros: t.cod, status: 'ATIVO' });
    tecMap.set(t.nome, id);
  }
  for (const t of TIPO) {
    const id = await ins(conn, 'tipos_ativo', { business_unit_id: buId, nome: t.nome, codigo_terceiros: t.cod, status: 'ATIVO' });
    tipoMap.set(t.nome, id);
  }
  for (const m of MODELOS) {
    const id = await ins(conn, 'modelos_ativo', {
      business_unit_id: buId,
      fabricante_id:    fabMap.get(m.fab),
      tecnologia_id:    tecMap.get(m.tec),
      tipo_ativo_id:    tipoMap.get(m.tipo),
      nome:             m.nome,
      part_number:      m.part,
      codigo_terceiros: m.cod,
      status:           'ATIVO',
    });
    modMap.set(m.cod, id);
  }
  return { fabMap, tecMap, tipoMap, modMap };
}

// ─── Create ciclo with full history ──────────────────────────────────────────
async function createCiclo(conn, {
  buId, ativoId, clienteId, projetoId, contratoId, localidadeId,
  status, dataInicio, situacao, prevCicloId,
}) {
  const year = dataInicio.slice(0, 4);
  const cod  = nextCicloCode(year);

  let dataAtivacao         = null;
  let dataPrevImpl         = null;
  let dataSolDev           = null;
  let dataDev              = null;
  let dataFim              = null;
  let motivoDev            = null;
  let parcTotal            = null;
  let parcAtual            = null;
  let valorAmort           = null;
  let saldoResidual        = null;
  let parcelas             = null;

  if (['ATIVO','EM_PROCESSO_DEVOLUCAO','DEVOLVIDO'].includes(status)) {
    dataAtivacao  = addDays(dataInicio, 14);
    dataPrevImpl  = addDays(dataInicio, 7);
    parcTotal     = 36;
    parcAtual     = Math.floor((new Date('2026-06-12') - new Date(dataAtivacao)) / (1000*60*60*24*30));
    parcAtual     = Math.min(parcAtual, parcTotal);
    valorAmort    = parseFloat((Math.random() * 200 + 50).toFixed(2));
    saldoResidual = parseFloat((valorAmort * (parcTotal - parcAtual)).toFixed(2));
  }
  if (status === 'EM_IMPLANTACAO') {
    dataPrevImpl = addDays(dataInicio, 7);
  }
  if (status === 'EM_PROCESSO_DEVOLUCAO') {
    dataSolDev = addDays(dataAtivacao, 300);
    motivoDev  = 'Solicitação de devolução por reestruturação do contrato. Redução de pontos na unidade.';
  }
  if (status === 'DEVOLVIDO') {
    dataSolDev = addDays(dataAtivacao, 300);
    dataDev    = addDays(dataSolDev, 15);
    dataFim    = dataDev;
    motivoDev  = 'Devolução por encerramento parcial do contrato. Equipamento em bom estado.';
  }

  const cicloSituacao = status === 'DEVOLVIDO' ? 'ENCERRADO' : 'ATIVO';

  const cicloId = await ins(conn, 'base_instalada_ciclos', {
    business_unit_id:          buId,
    ciclo_codigo:              cod,
    ativo_id:                  ativoId,
    cliente_id:                clienteId,
    projeto_id:                projetoId,
    contrato_id:               contratoId,
    localidade_id:             localidadeId,
    status,
    monitoramento:             1,
    troca_tecnica:             0,
    observacao:                getObs(status),
    localizacao:               'Instalado conforme mapa de rede do cliente.',
    valor_amortizacao:         valorAmort,
    parcela_total:             parcTotal,
    parcela_atual:             parcAtual,
    saldo_residual:            saldoResidual,
    data_inicio:               dataInicio,
    data_ativacao:             dataAtivacao,
    data_prevista_implantacao: dataPrevImpl,
    data_solicitacao_devolucao: dataSolDev,
    data_devolucao:            dataDev,
    data_fim:                  dataFim,
    motivo_devolucao:          motivoDev,
    situacao:                  cicloSituacao,
    ciclo_substituto_id:       prevCicloId || null,
    ultimo_status_em:          NOW,
    ultimo_status_por:         CHANGED_BY,
  });

  // History entries
  const transitions = [];
  if (['PENDENTE','EM_IMPLANTACAO','ATIVO','EM_PROCESSO_DEVOLUCAO','DEVOLVIDO'].includes(status)) {
    transitions.push({ anterior: null, novo: 'PENDENTE', at: dataInicio + ' 08:00:00', motivo: 'Início do ciclo. Equipamento alocado ao projeto.' });
  }
  if (['EM_IMPLANTACAO','ATIVO','EM_PROCESSO_DEVOLUCAO','DEVOLVIDO'].includes(status)) {
    transitions.push({ anterior: 'PENDENTE', novo: 'EM_IMPLANTACAO', at: addDays(dataInicio, 3) + ' 10:00:00', motivo: 'Equipamento enviado ao cliente. Instalação iniciada.' });
  }
  if (['ATIVO','EM_PROCESSO_DEVOLUCAO','DEVOLVIDO'].includes(status)) {
    transitions.push({ anterior: 'EM_IMPLANTACAO', novo: 'ATIVO', at: (dataAtivacao || dataInicio) + ' 14:00:00', motivo: 'Instalação concluída e homologada. Equipamento em operação.' });
  }
  if (['EM_PROCESSO_DEVOLUCAO','DEVOLVIDO'].includes(status)) {
    transitions.push({ anterior: 'ATIVO', novo: 'EM_PROCESSO_DEVOLUCAO', at: (dataSolDev || dataInicio) + ' 09:00:00', motivo: motivoDev || 'Solicitação de devolução recebida.' });
  }
  if (status === 'DEVOLVIDO') {
    transitions.push({ anterior: 'EM_PROCESSO_DEVOLUCAO', novo: 'DEVOLVIDO', at: (dataDev || dataInicio) + ' 16:00:00', motivo: 'Equipamento retirado e recebido no almoxarifado. Ciclo encerrado.' });
  }

  for (const t of transitions) {
    await ins(conn, 'ciclo_status_history', {
      ciclo_id:        cicloId,
      business_unit_id: buId,
      status_anterior: t.anterior,
      status_novo:     t.novo,
      motivo:          t.motivo,
      changed_by:      CHANGED_BY,
      changed_at:      t.at,
    });
  }

  return cicloId;
}

// ─── Seed one project ─────────────────────────────────────────────────────────
async function seedProject(conn, spec, catalogsByBu) {
  const cat = catalogsByBu[spec.buId];
  const { fabMap, tecMap, tipoMap, modMap } = cat;
  const buId = spec.buId;

  console.log(`  → ${spec.projeto.nome}`);

  // Cliente
  const clienteId = await ins(conn, 'clientes', {
    business_unit_id: buId,
    razao_social:     spec.cliente.razaoSocial,
    nome_fantasia:    spec.cliente.nomeFantasia,
    cnpj:             spec.cliente.cnpj,
    endereco:         spec.cliente.endereco,
    codigo_terceiros: spec.cliente.codigoTerceiros,
    status:           'ATIVO',
  });

  // Localidades
  const locIds = {};
  for (const loc of spec.localidades) {
    const id = await ins(conn, 'localidades', {
      business_unit_id:    buId,
      cliente_id:          clienteId,
      codigo_localidade:   loc.cod,
      nome:                loc.nome,
      tipo_localidade:     loc.tipo,
      cnpj_unidade:        loc.cnpj || null,
      endereco:            loc.end,
      cidade:              loc.cidade,
      estado:              loc.uf,
      cep:                 loc.cep,
      responsavel_nome:    loc.resp || null,
      responsavel_email:   loc.email || null,
      status:              'ATIVO',
    });
    locIds[loc.cod] = id;
  }
  const locIdArr = Object.values(locIds);

  // Projeto
  const projetoId = await ins(conn, 'projetos', {
    business_unit_id: buId,
    codigo_projeto:   spec.projeto.codigo,
    nome_projeto:     spec.projeto.nome,
    descricao:        spec.projeto.descricao,
    segmento:         spec.projeto.segmento,
    data_inicio:      spec.projeto.dataInicio,
    data_fim:         spec.projeto.dataFim,
    status:           'ATIVO',
  });

  // Vínculo cliente_projetos
  await ins(conn, 'cliente_projetos', {
    business_unit_id: buId,
    cliente_id:       clienteId,
    projeto_id:       projetoId,
    ativo:            1,
  });

  // user_project_access: PROJECT_RESTRICTED para este projeto específico
  await ins(conn, 'user_project_access', {
    user_id:          CHANGED_BY,
    business_unit_id: buId,
    projeto_id:       projetoId,
    access_type:      'PROJECT_RESTRICTED',
    ativo:            1,
  });

  // Contratos
  const contratoIds = [];
  for (const ct of spec.contratos) {
    const ctId = await ins(conn, 'contratos', {
      business_unit_id: buId,
      projeto_id:       projetoId,
      numero_contrato:  ct.numero,
      tipo:             ct.tipo,
      descricao:        ct.descricao,
      data_inicio:      ct.dataInicio,
      data_fim:         ct.dataFim,
      status:           'ATIVO',
    });
    contratoIds.push(ctId);
    // Vínculo cliente_contratos
    await ins(conn, 'cliente_contratos', {
      business_unit_id: buId,
      cliente_id:       clienteId,
      contrato_id:      ctId,
      ativo:            1,
    });
  }
  const contratoId = contratoIds[0];

  // Ativos + Ciclos
  let ativoNum   = spec.patrimonioBase;
  let totalAtivos = 0;
  let totalCiclos = 0;

  for (const grupo of spec.ativosDist) {
    const modelDef = MODELOS.find(m => m.cod === grupo.modelCod);
    const modeloId = modMap.get(grupo.modelCod);
    const fabId    = fabMap.get(modelDef.fab);
    const tecId    = tecMap.get(modelDef.tec);
    const tipoId   = tipoMap.get(modelDef.tipo);

    for (let i = 0; i < grupo.count; i++) {
      ativoNum++;
      totalAtivos++;
      const serie      = `${grupo.prefix}-${pad(ativoNum, 6)}`;
      const patrimonio = `PAT-${pad(ativoNum, 6)}`;

      const ativoId = await ins(conn, 'ativos', {
        business_unit_id: buId,
        codigo_terceiros: grupo.modelCod,
        descricao:        modelDef.nome,
        numero_serie:     serie,
        patrimonio:       patrimonio,
        fabricante_id:    fabId,
        tecnologia_id:    tecId,
        modelo_id:        modeloId,
        tipo_ativo_id:    tipoId,
        status:           'ATIVO',
      });

      const locId = locIdArr[i % locIdArr.length];

      // Multi-ciclo: primeiro ciclo DEVOLVIDO (antigo), segundo ATIVO
      const isMulti = i < grupo.multi;
      if (isMulti) {
        const dataFirst  = addDays(spec.periodoInicio, i * 2);
        const firstCiclo = await createCiclo(conn, {
          buId, ativoId, clienteId, projetoId, contratoId, localidadeId: locId,
          status: 'DEVOLVIDO', dataInicio: dataFirst, prevCicloId: null,
        });
        totalCiclos++;

        // Segundo ciclo (ativo atual)
        const dataSecond = addDays(dataFirst, 400);
        await createCiclo(conn, {
          buId, ativoId, clienteId, projetoId, contratoId, localidadeId: locId,
          status: 'ATIVO', dataInicio: dataSecond, prevCicloId: firstCiclo,
        });
        totalCiclos++;
      } else {
        const dataInicio = addDays(spec.periodoInicio, i * 2 + 5);
        await createCiclo(conn, {
          buId, ativoId, clienteId, projetoId, contratoId, localidadeId: locId,
          status: grupo.status, dataInicio, prevCicloId: null,
        });
        totalCiclos++;
      }
    }
  }

  console.log(`     Ativos: ${totalAtivos}  |  Ciclos: ${totalCiclos}`);
  return { totalAtivos, totalCiclos };
}

// ─── MAIN ─────────────────────────────────────────────────────────────────────
async function main() {
  console.log(`\n${'═'.repeat(60)}`);
  console.log(`  Seed Demo — ${DRY ? 'DRY RUN' : 'LIVE'}`);
  console.log(`${'═'.repeat(60)}\n`);

  const conn = await mysql.createConnection(DB);
  console.log('✔ Conectado.\n');

  try {
    // ── Fase 1: Limpeza ──────────────────────────────────────────────────────
    console.log(`${'─'.repeat(60)}`);
    console.log('[1] Limpando dados operacionais...');

    const CLEAN_TABLES = [
      'base_instalada_ciclos', 'localidades', 'contratos',
      'cliente_contratos', 'cliente_projetos', 'user_project_access',
      'ativos', 'modelos_ativo', 'projetos', 'clientes',
      'fabricantes', 'tecnologias', 'tipos_ativo',
    ];

    if (!DRY) {
      // Delete histórico de ciclos (sem deleted_at)
      const [hRes] = await conn.execute(
        `DELETE FROM ciclo_status_history WHERE business_unit_id IN (${BU_IDS.map(() => '?').join(',')})`,
        BU_IDS
      );
      console.log(`  ciclo_status_history (DELETE): ${hRes.affectedRows} registros`);

      for (const t of CLEAN_TABLES) {
        const n = await softDeleteAll(conn, t, BU_IDS);
        console.log(`  ${t.padEnd(30)}: ${n} registros`);
      }
    } else {
      console.log('  (DRY RUN — nenhum dado será apagado)');
    }

    // ── Fase 2: Catálogo por BU ──────────────────────────────────────────────
    console.log(`\n${'─'.repeat(60)}`);
    console.log('[2] Criando catálogo (fabricantes, tecnologias, tipos, modelos)...');

    const catalogsByBu = {};
    for (const buId of BU_IDS) {
      catalogsByBu[buId] = await buildCatalog(conn, buId);
    }
    console.log(`  Catálogo criado para ${BU_IDS.length} BUs.`);
    console.log(`    ${FAB.length} fabricantes | ${TEC.length} tecnologias | ${TIPO.length} tipos | ${MODELOS.length} modelos por BU.`);

    // ── Fase 3: Projetos ──────────────────────────────────────────────────────
    console.log(`\n${'─'.repeat(60)}`);
    console.log('[3] Criando projetos...\n');

    let grandAtivos = 0, grandCiclos = 0;
    for (const spec of SPECS) {
      const { totalAtivos, totalCiclos } = await seedProject(conn, spec, catalogsByBu);
      grandAtivos += totalAtivos;
      grandCiclos += totalCiclos;
    }

    console.log(`\n${'═'.repeat(60)}`);
    console.log('  CONCLUÍDO');
    console.log(`${'═'.repeat(60)}`);
    console.log(`  Projetos criados:   ${SPECS.length}`);
    console.log(`  Ativos criados:     ${grandAtivos}`);
    console.log(`  Ciclos criados:     ${grandCiclos}`);
    if (DRY) console.log('\n  (DRY RUN — nenhuma alteração gravada)');
    console.log('');
  } finally {
    await conn.end();
    console.log('Conexão encerrada.');
  }
}

main().catch(e => {
  console.error('\n❌ ERRO FATAL:', e.message);
  console.error(e.stack);
  process.exit(1);
});
