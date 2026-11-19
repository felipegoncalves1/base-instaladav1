import type { Knex } from 'knex';

/**
 * Seed idempotente — cria localidades de exemplo e associa aos ciclos da base instalada.
 *
 * Mapeamento:
 *   Telecom Brasil S.A.  (proj1 – 5G SP)   → 3 localidades (TB-001, TB-002, TB-003)
 *   Conecta Fibra Ltda.  (proj2 – Fibra)   → 2 localidades (CF-001, CF-002)
 *   NetMob Operadora     (proj3 – 4G)      → 2 localidades (NM-001, NM-002)
 */

async function upsertLocalidade(
  knex: Knex,
  buId: number,
  clienteId: number,
  codigo: string,
  nome: string,
  extra: Record<string, unknown>,
): Promise<number> {
  const ex = await knex('localidades')
    .where({ business_unit_id: buId, cliente_id: clienteId, codigo_localidade: codigo })
    .whereNull('deleted_at')
    .first();
  if (ex) return ex.id;
  const [id] = await knex('localidades').insert({
    business_unit_id: buId,
    cliente_id: clienteId,
    codigo_localidade: codigo,
    nome,
    status: 'ATIVO',
    tipo_localidade: 'UNIDADE',
    ...extra,
  });
  return id;
}

async function linkCiclo(knex: Knex, buId: number, cicloCodigo: string, localidadeId: number) {
  await knex('base_instalada_ciclos')
    .where({ ciclo_codigo: cicloCodigo, business_unit_id: buId })
    .update({ localidade_id: localidadeId });
}

export async function seed(knex: Knex): Promise<void> {
  const bu = await knex('business_units').whereNull('deleted_at').first();
  if (!bu) { console.log('[localidades-sample] Nenhuma BU encontrada.'); return; }
  const buId: number = bu.id;

  // ─── Busca clientes pelo CNPJ ─────────────────────────────────────────────
  const cliTeleBR  = await knex('clientes').where({ business_unit_id: buId, cnpj: '11111111000101' }).first();
  const cliConecta = await knex('clientes').where({ business_unit_id: buId, cnpj: '22222222000102' }).first();
  const cliNetMob  = await knex('clientes').where({ business_unit_id: buId, cnpj: '33333333000103' }).first();

  if (!cliTeleBR || !cliConecta || !cliNetMob) {
    console.log('[localidades-sample] Clientes sample não encontrados — execute o seed operacional primeiro.');
    return;
  }

  // ─── 1. Localidades — Telecom Brasil S.A. (Projeto 5G São Paulo) ─────────
  const locTeleBR1 = await upsertLocalidade(knex, buId, cliTeleBR.id, 'TB-001', 'Torre Paulista SP', {
    endereco: 'Av. Paulista', numero: '1000',
    bairro: 'Bela Vista', cidade: 'São Paulo', estado: 'SP', cep: '01310-100',
    responsavel_nome: 'Carlos Eduardo Lima',
    responsavel_telefone: '(11) 3210-4500',
    responsavel_email: 'carlos.lima@telebr.com.br',
    tipo_localidade: 'UNIDADE',
  });

  const locTeleBR2 = await upsertLocalidade(knex, buId, cliTeleBR.id, 'TB-002', 'Site Berrini SP', {
    endereco: 'Av. Eng. Luís Carlos Berrini', numero: '1800',
    bairro: 'Cidade Monções', cidade: 'São Paulo', estado: 'SP', cep: '04571-000',
    responsavel_nome: 'Patricia Sousa',
    responsavel_telefone: '(11) 3040-7200',
    responsavel_email: 'patricia.sousa@telebr.com.br',
    tipo_localidade: 'ESCRITORIO',
  });

  const locTeleBR3 = await upsertLocalidade(knex, buId, cliTeleBR.id, 'TB-003', 'Node Guarulhos GRU', {
    endereco: 'Av. Guarulhos', numero: '450',
    bairro: 'Centro', cidade: 'Guarulhos', estado: 'SP', cep: '07111-000',
    responsavel_nome: 'Roberto Andrade',
    responsavel_telefone: '(11) 2440-8800',
    responsavel_email: 'roberto.andrade@telebr.com.br',
    tipo_localidade: 'CD',
  });

  // ─── 2. Localidades — Conecta Fibra Ltda. (Expansão Fibra Interior SP) ───
  const locConecta1 = await upsertLocalidade(knex, buId, cliConecta.id, 'CF-001', 'Central Campinas CPS', {
    endereco: 'Rua José Paulino', numero: '200',
    bairro: 'Centro', cidade: 'Campinas', estado: 'SP', cep: '13013-001',
    responsavel_nome: 'Fernanda Oliveira',
    responsavel_telefone: '(19) 3232-1100',
    responsavel_email: 'fernanda@conectafibra.com.br',
    tipo_localidade: 'MATRIZ',
  });

  const locConecta2 = await upsertLocalidade(knex, buId, cliConecta.id, 'CF-002', 'Nó Sorocaba SOC', {
    endereco: 'Av. São Paulo', numero: '890',
    bairro: 'Além Ponte', cidade: 'Sorocaba', estado: 'SP', cep: '18065-000',
    responsavel_nome: 'Diego Martins',
    responsavel_telefone: '(15) 3222-4400',
    responsavel_email: 'diego.martins@conectafibra.com.br',
    tipo_localidade: 'FILIAL',
  });

  // ─── 3. Localidades — NetMob Operadora S.A. (Manutenção Rede 4G Legacy) ──
  const locNetMob1 = await upsertLocalidade(knex, buId, cliNetMob.id, 'NM-001', 'Estação Faria Lima FL-01', {
    endereco: 'Av. Brig. Faria Lima', numero: '3000',
    bairro: 'Itaim Bibi', cidade: 'São Paulo', estado: 'SP', cep: '01452-000',
    responsavel_nome: 'André Campos',
    responsavel_telefone: '(11) 3500-9900',
    responsavel_email: 'andre.campos@netmob.com.br',
    tipo_localidade: 'ESCRITORIO',
  });

  const locNetMob2 = await upsertLocalidade(knex, buId, cliNetMob.id, 'NM-002', 'Tower Lapa LAP-02', {
    endereco: 'Rua Catão', numero: '500',
    bairro: 'Lapa', cidade: 'São Paulo', estado: 'SP', cep: '05049-001',
    responsavel_nome: 'Juliana Ferraz',
    responsavel_telefone: '(11) 3672-0011',
    responsavel_email: 'juliana.ferraz@netmob.com.br',
    tipo_localidade: 'UNIDADE',
  });

  // ─── 4. Vincula localidades aos ciclos sample ativos ──────────────────────
  //
  //  BI-SAMPLE-001 (SP-01 / TeleBR  / proj1 / ctr1 / ATIVO)           → TB-001 Torre Paulista SP
  //  BI-SAMPLE-002 (SP-02 / TeleBR  / proj1 / ctr1 / ATIVO monitor)   → TB-002 Site Berrini SP
  //  BI-SAMPLE-003 (SP-03 / Conecta / proj2 / ctr2 / EM_IMPLANTACAO)  → CF-001 Central Campinas CPS
  //  BI-SAMPLE-004 (SP-04 / TeleBR  / proj1 / ctr4 / ATIVO)           → TB-003 Node Guarulhos GRU
  //  BI-SAMPLE-005 (SP-05 / NetMob  / proj3 / ctr3 / ATIVO)           → NM-001 Estação Faria Lima FL-01
  //  BI-SAMPLE-006 (SP-06 / Conecta / proj2 / ctr2 / ATIVO)           → CF-002 Nó Sorocaba SOC
  //  BI-SAMPLE-007 (SP-09 / NetMob  / proj3 / ctr3 / EM_DEVOLUCAO)    → NM-002 Tower Lapa LAP-02

  await linkCiclo(knex, buId, 'BI-SAMPLE-001', locTeleBR1);
  await linkCiclo(knex, buId, 'BI-SAMPLE-002', locTeleBR2);
  await linkCiclo(knex, buId, 'BI-SAMPLE-003', locConecta1);
  await linkCiclo(knex, buId, 'BI-SAMPLE-004', locTeleBR3);
  await linkCiclo(knex, buId, 'BI-SAMPLE-005', locNetMob1);
  await linkCiclo(knex, buId, 'BI-SAMPLE-006', locConecta2);
  await linkCiclo(knex, buId, 'BI-SAMPLE-007', locNetMob2);

  // ─── 5. Ciclos reais do usuário (não-sample) sem localidade → auto-vincula ─
  const ciclosSemLoc = await knex('base_instalada_ciclos as bic')
    .where({ 'bic.business_unit_id': buId, 'bic.situacao': 'ATIVO' })
    .whereNull('bic.deleted_at')
    .whereNull('bic.localidade_id')
    .whereNotNull('bic.cliente_id')
    .whereNot('bic.ciclo_codigo', 'like', 'BI-SAMPLE-%')
    .select('bic.id', 'bic.ciclo_codigo', 'bic.cliente_id');

  let autoVinculados = 0;
  for (const ciclo of ciclosSemLoc) {
    const loc = await knex('localidades')
      .where({ business_unit_id: buId, cliente_id: ciclo.cliente_id, status: 'ATIVO' })
      .whereNull('deleted_at')
      .first();
    if (loc) {
      await knex('base_instalada_ciclos').where({ id: ciclo.id }).update({ localidade_id: loc.id });
      console.log(`[localidades-sample] Auto-vinculado: ${ciclo.ciclo_codigo} → ${loc.nome}`);
      autoVinculados++;
    }
  }

  console.log(`\n[localidades-sample] ✓ BU "${bu.name}" (id=${buId})`);
  console.log(`[localidades-sample] ✓ 7 localidades criadas/verificadas`);
  console.log(`[localidades-sample]   TeleBR  → TB-001 Torre Paulista SP | TB-002 Site Berrini SP | TB-003 Node Guarulhos GRU`);
  console.log(`[localidades-sample]   Conecta → CF-001 Central Campinas CPS | CF-002 Nó Sorocaba SOC`);
  console.log(`[localidades-sample]   NetMob  → NM-001 Estação Faria Lima FL-01 | NM-002 Tower Lapa LAP-02`);
  console.log(`[localidades-sample] ✓ 7 ciclos sample vinculados`);
  if (autoVinculados) console.log(`[localidades-sample] ✓ ${autoVinculados} ciclos reais auto-vinculados`);
}
