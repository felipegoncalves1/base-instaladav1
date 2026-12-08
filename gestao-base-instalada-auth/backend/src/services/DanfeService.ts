import { XMLParser } from 'fast-xml-parser';
import PDFDocument from 'pdfkit';
import { formatCnpj as formatCnpjValue, isCnpjFormat } from '../utils/cnpj';

// ─── Types ────────────────────────────────────────────────────────────────────

export interface NfeParsedData {
  chave_acesso: string | null;
  numero: string | null;
  serie: string | null;
  data_emissao: string | null;        // YYYY-MM-DD
  data_emissao_formatted: string | null; // DD/MM/YYYY
  natureza_operacao: string | null;
  emitente: {
    cnpj: string | null;
    nome: string | null;
    fantasia: string | null;
    ie: string | null;
    logradouro: string | null;
    numero: string | null;
    bairro: string | null;
    municipio: string | null;
    uf: string | null;
    cep: string | null;
    fone: string | null;
  };
  destinatario: {
    cnpj_cpf: string | null;
    nome: string | null;
    ie: string | null;
    logradouro: string | null;
    numero: string | null;
    bairro: string | null;
    municipio: string | null;
    uf: string | null;
    cep: string | null;
  };
  itens: Array<{
    numero: string;
    codigo: string;
    descricao: string;
    ncm: string;
    cfop: string;
    unidade: string;
    quantidade: string;
    valor_unitario: string;
    valor_total: string;
  }>;
  totais: {
    base_calculo_icms: string | null;
    valor_icms: string | null;
    valor_ipi: string | null;
    valor_pis: string | null;
    valor_cofins: string | null;
    valor_produtos: string | null;
    valor_frete: string | null;
    valor_seguro: string | null;
    desconto: string | null;
    outras_despesas: string | null;
    valor_total_nf: string | null;
  };
  protocolo: string | null;
  data_autorizacao: string | null;
  data_autorizacao_formatted: string | null;
  xMotivo: string | null;
}

// ─── Helpers ──────────────────────────────────────────────────────────────────

function str(v: any): string | null {
  if (v === undefined || v === null) return null;
  const s = String(v).trim();
  return s || null;
}

function formatDate(iso: string | null): string | null {
  if (!iso) return null;
  const m = iso.match(/^(\d{4})-(\d{2})-(\d{2})/);
  if (!m) return null;
  return `${m[3]}/${m[2]}/${m[1]}`;
}

function formatCnpj(v: string | null): string | null {
  if (!v) return null;
  if (isCnpjFormat(v)) return formatCnpjValue(v); // numérico ou alfanumérico
  const d = v.replace(/\D/g, '');
  if (d.length === 11) return d.replace(/^(\d{3})(\d{3})(\d{3})(\d{2})$/, '$1.$2.$3-$4');
  return v;
}

function formatCep(v: string | null): string | null {
  if (!v) return null;
  const d = v.replace(/\D/g, '');
  if (d.length === 8) return d.replace(/^(\d{5})(\d{3})$/, '$1-$2');
  return v;
}

function formatFone(v: string | null): string | null {
  if (!v) return null;
  const d = v.replace(/\D/g, '');
  if (d.length === 11) return d.replace(/^(\d{2})(\d{5})(\d{4})$/, '($1) $2-$3');
  if (d.length === 10) return d.replace(/^(\d{2})(\d{4})(\d{4})$/, '($1) $2-$3');
  return v;
}

function brl(v: any): string {
  const n = parseFloat(String(v ?? '0'));
  if (isNaN(n)) return '0,00';
  return n.toLocaleString('pt-BR', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
}

function extractChave(infNFe: any): string | null {
  const id = infNFe?.['@_Id'];
  if (id && typeof id === 'string') {
    const ch = id.replace(/^NFe/, '');
    if (ch.length === 44) return ch;
  }
  return null;
}

function normalizeDet(det: any): any[] {
  if (!det) return [];
  return Array.isArray(det) ? det : [det];
}

// ─── Parser ───────────────────────────────────────────────────────────────────

export class DanfeService {

  static parseNfeXml(xmlString: string): NfeParsedData {
    if (typeof xmlString !== 'string') {
      throw Object.assign(new Error('XML inválido ou mal-formado.'), { status: 400 });
    }
    // NF-e não usa DTD. Com <!DOCTYPE> o parser expandia entidades internas
    // (risco de "billion laughs", que trava o servidor): recusado.
    if (/<!DOCTYPE/i.test(xmlString)) {
      throw Object.assign(new Error('XML inválido ou mal-formado.'), { status: 400 });
    }
    const parser = new XMLParser({
      ignoreAttributes: false,
      attributeNamePrefix: '@_',
      parseTagValue: false,
      trimValues: true,
    });

    let parsed: any;
    try {
      parsed = parser.parse(xmlString);
    } catch {
      throw Object.assign(new Error('XML inválido ou mal-formado.'), { status: 400 });
    }

    // Support both <nfeProc> and bare <NFe>
    const root = parsed?.nfeProc ?? parsed?.NFe ?? parsed;
    const nfe = root?.NFe ?? root;
    const infNFe = nfe?.infNFe;

    if (!infNFe) {
      throw Object.assign(new Error('XML não é uma NF-e válida (infNFe não encontrado).'), { status: 400 });
    }

    // Chave de acesso
    let chave_acesso = extractChave(infNFe);
    if (!chave_acesso) {
      // Try from protNFe
      const prot = root?.protNFe ?? parsed?.nfeProc?.protNFe;
      chave_acesso = str(prot?.infProt?.chNFe);
    }

    // IDE
    const ide = infNFe.ide ?? {};
    const numero  = str(ide.nNF);
    const serie   = str(ide.serie);
    const dhEmi   = str(ide.dhEmi) ?? str(ide.dEmi);
    const data_emissao = dhEmi ? dhEmi.substring(0, 10) : null;

    // Emitente
    const emit    = infNFe.emit ?? {};
    const ender   = emit.enderEmit ?? {};
    const emitente = {
      cnpj:       formatCnpj(str(emit.CNPJ) ?? str(emit.CPF)),
      nome:       str(emit.xNome),
      fantasia:   str(emit.xFant),
      ie:         str(emit.IE),
      logradouro: str(ender.xLgr),
      numero:     str(ender.nro),
      bairro:     str(ender.xBairro),
      municipio:  str(ender.xMun),
      uf:         str(ender.UF),
      cep:        formatCep(str(ender.CEP)),
      fone:       formatFone(str(emit.fone) ?? str(ender.fone)),
    };

    // Destinatário
    const dest    = infNFe.dest ?? {};
    const enderD  = dest.enderDest ?? {};
    const destinatario = {
      cnpj_cpf:   formatCnpj(str(dest.CNPJ) ?? str(dest.CPF)),
      nome:       str(dest.xNome),
      ie:         str(dest.IE),
      logradouro: str(enderD.xLgr),
      numero:     str(enderD.nro),
      bairro:     str(enderD.xBairro),
      municipio:  str(enderD.xMun),
      uf:         str(enderD.UF),
      cep:        formatCep(str(enderD.CEP)),
    };

    // Itens
    const dets = normalizeDet(infNFe.det);
    const itens = dets.map((d: any) => {
      const prod = d.prod ?? {};
      const imposto = d.imposto ?? {};
      const ipi = imposto.IPI?.IPITrib ?? imposto.IPI?.IPINT ?? {};
      return {
        numero:         str(d['@_nItem']) ?? '',
        codigo:         str(prod.cProd) ?? '',
        descricao:      str(prod.xProd) ?? '',
        ncm:            str(prod.NCM) ?? '',
        cfop:           str(prod.CFOP) ?? '',
        unidade:        str(prod.uCom) ?? '',
        quantidade:     brl(prod.qCom),
        valor_unitario: brl(prod.vUnCom),
        valor_total:    brl(prod.vProd),
      };
    });

    // Totais
    const icmsTot = infNFe.total?.ICMSTot ?? {};
    const totais = {
      base_calculo_icms: brl(icmsTot.vBC),
      valor_icms:        brl(icmsTot.vICMS),
      valor_ipi:         brl(icmsTot.vIPI),
      valor_pis:         brl(icmsTot.vPIS),
      valor_cofins:      brl(icmsTot.vCOFINS),
      valor_produtos:    brl(icmsTot.vProd),
      valor_frete:       brl(icmsTot.vFrete),
      valor_seguro:      brl(icmsTot.vSeg),
      desconto:          brl(icmsTot.vDesc),
      outras_despesas:   brl(icmsTot.vOutro),
      valor_total_nf:    brl(icmsTot.vNF),
    };

    // Protocolo
    const infProt = root?.protNFe?.infProt ?? parsed?.nfeProc?.protNFe?.infProt ?? {};
    const protocolo          = str(infProt.nProt);
    const dhRecbto           = str(infProt.dhRecbto);
    const data_autorizacao   = dhRecbto ? dhRecbto.substring(0, 10) : null;
    const xMotivo            = str(infProt.xMotivo);

    return {
      chave_acesso,
      numero,
      serie,
      data_emissao,
      data_emissao_formatted: formatDate(data_emissao),
      natureza_operacao: str(ide.natOp),
      emitente,
      destinatario,
      itens,
      totais,
      protocolo,
      data_autorizacao,
      data_autorizacao_formatted: formatDate(data_autorizacao),
      xMotivo,
    };
  }

  // ─── PDF Generator ────────────────────────────────────────────────────────

  static async generateDanfePdf(xmlString: string): Promise<Buffer> {
    const d = this.parseNfeXml(xmlString);
    return new Promise((resolve, reject) => {
      const doc = new PDFDocument({ size: 'A4', margin: 0 });
      const chunks: Buffer[] = [];
      doc.on('data', (c: Buffer) => chunks.push(c));
      doc.on('end', () => resolve(Buffer.concat(chunks)));
      doc.on('error', reject);

      const W = 595.28;
      const ml = 20, mr = 20;
      const cw = W - ml - mr;  // content width
      let y = 20;

      const LINE_H  = 14;
      const SECTION = 18;

      function hline(yy: number, x1 = ml, x2 = W - mr) {
        doc.moveTo(x1, yy).lineTo(x2, yy).strokeColor('#cccccc').lineWidth(0.5).stroke();
      }
      function vline(x: number, y1: number, y2: number) {
        doc.moveTo(x, y1).lineTo(x, y2).strokeColor('#cccccc').lineWidth(0.5).stroke();
      }
      function box(x: number, yy: number, w: number, h: number, fill?: string) {
        if (fill) doc.rect(x, yy, w, h).fillColor(fill).fill();
        doc.rect(x, yy, w, h).strokeColor('#aaaaaa').lineWidth(0.5).stroke();
      }
      function label(text: string, x: number, yy: number, w: number) {
        doc.font('Helvetica').fontSize(6).fillColor('#777777').text(text, x + 2, yy + 2, { width: w - 4, lineBreak: false });
      }
      function value(text: string, x: number, yy: number, w: number, opts: any = {}) {
        doc.font(opts.bold ? 'Helvetica-Bold' : 'Helvetica')
           .fontSize(opts.size ?? 8)
           .fillColor(opts.color ?? '#111111')
           .text(text, x + 2, yy + 10, { width: w - 4, lineBreak: false, align: opts.align ?? 'left' });
      }
      function field(lbl: string, val: string | null, x: number, yy: number, w: number, h = SECTION, opts: any = {}) {
        box(x, yy, w, h);
        label(lbl, x, yy, w);
        value(val ?? '—', x, yy, w, opts);
        return yy + h;
      }

      // ── HEADER ─────────────────────────────────────────────────────────────
      // Emitente block (left 2/3)
      const emitW = Math.floor(cw * 0.62);
      const idW   = cw - emitW;

      box(ml, y, emitW, 60);
      doc.font('Helvetica-Bold').fontSize(10).fillColor('#111111')
         .text(d.emitente.nome ?? 'EMITENTE', ml + 4, y + 6, { width: emitW - 8 });
      if (d.emitente.fantasia) {
        doc.font('Helvetica').fontSize(7.5).fillColor('#555555')
           .text(d.emitente.fantasia, ml + 4, y + 20, { width: emitW - 8 });
      }
      const enderEmit = [
        d.emitente.logradouro, d.emitente.numero ? `nº ${d.emitente.numero}` : null,
        d.emitente.bairro, d.emitente.municipio,
        d.emitente.uf, d.emitente.cep,
      ].filter(Boolean).join(', ');
      doc.font('Helvetica').fontSize(7).fillColor('#333333')
         .text(enderEmit, ml + 4, y + 31, { width: emitW - 8 });
      if (d.emitente.fone) {
        doc.font('Helvetica').fontSize(7).fillColor('#555555')
           .text(`Fone: ${d.emitente.fone}`, ml + 4, y + 42, { width: emitW - 8 });
      }

      // ID block (right 1/3) — DANFE title + NF number
      box(ml + emitW, y, idW, 60, '#f5f5f5');
      doc.font('Helvetica-Bold').fontSize(9).fillColor('#333333')
         .text('DANFE', ml + emitW + 2, y + 5, { width: idW - 4, align: 'center' });
      doc.font('Helvetica').fontSize(6.5).fillColor('#555555')
         .text('Documento Auxiliar da', ml + emitW + 2, y + 16, { width: idW - 4, align: 'center' });
      doc.font('Helvetica').fontSize(6.5).fillColor('#555555')
         .text('Nota Fiscal Eletrônica', ml + emitW + 2, y + 23, { width: idW - 4, align: 'center' });
      doc.font('Helvetica-Bold').fontSize(10).fillColor('#111111')
         .text(`Nº ${d.numero ?? '—'}`, ml + emitW + 2, y + 35, { width: idW - 4, align: 'center' });
      doc.font('Helvetica').fontSize(8).fillColor('#333333')
         .text(`Série: ${d.serie ?? '—'}`, ml + emitW + 2, y + 48, { width: idW - 4, align: 'center' });

      y += 62;

      // ── CHAVE DE ACESSO ────────────────────────────────────────────────────
      const chaveH = 22;
      box(ml, y, cw, chaveH, '#f9f9f9');
      label('CHAVE DE ACESSO', ml, y, cw);
      if (d.chave_acesso) {
        const formatted = d.chave_acesso.replace(/(\d{4})/g, '$1 ').trim();
        doc.font('Helvetica').fontSize(7.5).fillColor('#111111')
           .text(formatted, ml + 4, y + 10, { width: cw - 8, align: 'center', lineBreak: false });
      } else {
        value('Chave de acesso não disponível', ml, y, cw, { color: '#999' });
      }
      y += chaveH + 2;

      // ── NF DATA ROW ────────────────────────────────────────────────────────
      const nfW1 = Math.floor(cw * 0.3);
      const nfW2 = Math.floor(cw * 0.25);
      const nfW3 = cw - nfW1 - nfW2;
      field('NATUREZA DA OPERAÇÃO', d.natureza_operacao, ml,         y, nfW1);
      field('DATA DE EMISSÃO',      d.data_emissao_formatted, ml + nfW1, y, nfW2);
      field('CNPJ EMITENTE',        d.emitente.cnpj,          ml + nfW1 + nfW2, y, nfW3);
      y += SECTION + 2;

      // ── DESTINATÁRIO ────────────────────────────────────────────────────────
      doc.font('Helvetica-Bold').fontSize(6.5).fillColor('#555555')
         .text('DESTINATÁRIO / REMETENTE', ml + 2, y + 1);
      y += 10;

      const dstW1 = Math.floor(cw * 0.55);
      const dstW2 = Math.floor(cw * 0.25);
      const dstW3 = cw - dstW1 - dstW2;
      field('NOME / RAZÃO SOCIAL', d.destinatario.nome, ml,              y, dstW1);
      field('CNPJ / CPF',          d.destinatario.cnpj_cpf, ml + dstW1, y, dstW2);
      field('IE',                  d.destinatario.ie,  ml + dstW1 + dstW2, y, dstW3);
      y += SECTION;

      const endDst = [
        d.destinatario.logradouro,
        d.destinatario.numero ? `nº ${d.destinatario.numero}` : null,
        d.destinatario.bairro,
      ].filter(Boolean).join(', ');
      field('ENDEREÇO',   endDst || null, ml,              y, dstW1);
      field('MUNICÍPIO',  d.destinatario.municipio, ml + dstW1, y, dstW2);
      field('UF / CEP',   [d.destinatario.uf, d.destinatario.cep].filter(Boolean).join(' — ') || null, ml + dstW1 + dstW2, y, dstW3);
      y += SECTION + 4;

      // ── PRODUTOS ────────────────────────────────────────────────────────────
      doc.font('Helvetica-Bold').fontSize(6.5).fillColor('#555555')
         .text('DADOS DOS PRODUTOS / SERVIÇOS', ml + 2, y + 1);
      y += 10;

      const cols = [
        { label: 'Nº',           w: 20 },
        { label: 'CÓDIGO',       w: 50 },
        { label: 'DESCRIÇÃO',    w: 160 },
        { label: 'NCM',          w: 45 },
        { label: 'CFOP',         w: 30 },
        { label: 'UN',           w: 25 },
        { label: 'QTD',          w: 45 },
        { label: 'VL. UNIT.',    w: 55 },
        { label: 'VL. TOTAL',    w: 55 },
      ];
      const rowH = 16;

      // Header row
      let cx = ml;
      doc.rect(ml, y, cw, rowH).fillColor('#e8e8e8').fill();
      doc.rect(ml, y, cw, rowH).strokeColor('#aaaaaa').lineWidth(0.5).stroke();
      for (const col of cols) {
        if (cx > ml) vline(cx, y, y + rowH);
        doc.font('Helvetica-Bold').fontSize(6.5).fillColor('#333333')
           .text(col.label, cx + 2, y + 5, { width: col.w - 4, lineBreak: false, align: 'center' });
        cx += col.w;
      }
      y += rowH;

      // Data rows (max 20 items to avoid page overflow)
      const maxItems = Math.min(d.itens.length, 20);
      for (let i = 0; i < maxItems; i++) {
        const item = d.itens[i];
        const bg = i % 2 === 0 ? '#ffffff' : '#fafafa';
        doc.rect(ml, y, cw, rowH).fillColor(bg).fill();
        doc.rect(ml, y, cw, rowH).strokeColor('#dddddd').lineWidth(0.3).stroke();

        cx = ml;
        const vals = [item.numero, item.codigo, item.descricao, item.ncm, item.cfop, item.unidade, item.quantidade, item.valor_unitario, item.valor_total];
        const aligns = ['center', 'left', 'left', 'center', 'center', 'center', 'right', 'right', 'right'];
        for (let j = 0; j < cols.length; j++) {
          if (cx > ml) vline(cx, y, y + rowH);
          doc.font('Helvetica').fontSize(7).fillColor('#111111')
             .text(vals[j] ?? '', cx + 2, y + 5, { width: cols[j].w - 4, lineBreak: false, align: aligns[j] as any });
          cx += cols[j].w;
        }
        y += rowH;
      }

      if (d.itens.length > 20) {
        doc.font('Helvetica').fontSize(6.5).fillColor('#888888')
           .text(`... e mais ${d.itens.length - 20} itens (ver XML completo)`, ml + 4, y + 4);
        y += 14;
      }
      y += 4;

      // ── TOTAIS ────────────────────────────────────────────────────────────
      doc.font('Helvetica-Bold').fontSize(6.5).fillColor('#555555')
         .text('CÁLCULO DO IMPOSTO', ml + 2, y + 1);
      y += 10;

      const totW = Math.floor(cw / 6);
      const totRem = cw - totW * 5; // largura da última coluna (o resto da linha)
      const tCols = [
        { label: 'BC ICMS', val: d.totais.base_calculo_icms },
        { label: 'VL. ICMS', val: d.totais.valor_icms },
        { label: 'VL. IPI', val: d.totais.valor_ipi },
        { label: 'VL. PIS', val: d.totais.valor_pis },
        { label: 'VL. COFINS', val: d.totais.valor_cofins },
        { label: 'VL. TOTAL NF', val: d.totais.valor_total_nf },
      ];
      cx = ml;
      for (let i = 0; i < tCols.length; i++) {
        // Era totRem + totW: a última coluna terminava em x≈667, fora da folha A4 (595).
        const tw = i === tCols.length - 1 ? totRem : totW;
        field(tCols[i].label, tCols[i].val, cx, y, tw, SECTION, { align: 'right', bold: i === tCols.length - 1 });
        cx += tw;
      }
      y += SECTION + 2;

      // Produtos / Frete / Outros row
      const t2Cols = [
        { label: 'VL. PRODUTOS', val: d.totais.valor_produtos },
        { label: 'VL. FRETE', val: d.totais.valor_frete },
        { label: 'VL. SEGURO', val: d.totais.valor_seguro },
        { label: 'DESCONTO', val: d.totais.desconto },
        { label: 'OUTRAS DESP.', val: d.totais.outras_despesas },
      ];
      cx = ml;
      const tW2 = Math.floor(cw / 5);
      for (let i = 0; i < t2Cols.length; i++) {
        const tw = i === t2Cols.length - 1 ? cw - tW2 * 4 : tW2;
        field(t2Cols[i].label, t2Cols[i].val, cx, y, tw, SECTION, { align: 'right' });
        cx += tw;
      }
      y += SECTION + 4;

      // ── PROTOCOLO ────────────────────────────────────────────────────────
      if (d.protocolo) {
        const protH = 26;
        box(ml, y, cw, protH, '#f0f4f0');
        label('PROTOCOLO DE AUTORIZAÇÃO DE USO', ml, y, cw);
        const protText = [
          d.protocolo ? `Protocolo: ${d.protocolo}` : null,
          d.data_autorizacao_formatted ? `Autorizado em: ${d.data_autorizacao_formatted}` : null,
          d.xMotivo ?? null,
        ].filter(Boolean).join('   |   ');
        doc.font('Helvetica-Bold').fontSize(8).fillColor('#2d6a2d')
           .text(protText, ml + 4, y + 11, { width: cw - 8, lineBreak: false });
        y += protH + 2;
      }

      // ── FOOTER ────────────────────────────────────────────────────────────
      y += 6;
      hline(y);
      y += 4;
      doc.font('Helvetica').fontSize(6).fillColor('#aaaaaa')
         .text('Documento gerado pelo sistema de Gestão de Base Instalada — TecHub. Validade sujeita à autorização da SEFAZ.', ml, y, { width: cw, align: 'center' });

      doc.end();
    });
  }
}
