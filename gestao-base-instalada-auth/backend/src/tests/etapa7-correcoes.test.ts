/**
 * Correções no Node apontadas na etapa 7 da migração para .NET
 * (DANFE, anexos, eventos de domínio, erro em handler async).
 */
import express from 'express';
import type { AddressInfo } from 'net';
import type { Server } from 'http';
import { installAsyncRouteErrors } from '../api/middlewares/asyncRouteErrors';
import { errorHandler } from '../api/middlewares/errorHandler';
import { DanfeService } from '../services/DanfeService';
import { AttachmentsService } from '../services/AttachmentsService';
import { contentDisposition, originalNameUtf8, uploadMiddleware } from '../api/controllers/AttachmentsController';
import { DomainEventsController } from '../api/controllers/DomainEventsController';

async function withServer(app: express.Express, run: (base: string) => Promise<void>): Promise<void> {
  const server: Server = await new Promise(resolve => { const s = app.listen(0, () => resolve(s)); });
  try {
    await run(`http://127.0.0.1:${(server.address() as AddressInfo).port}`);
  } finally {
    await new Promise(resolve => server.close(resolve));
  }
}

describe('erro em handler async não derruba o processo', () => {
  it('exceção fora do try vira 500 genérico pelo errorHandler', async () => {
    installAsyncRouteErrors();
    const app = express();
    app.use(express.json());
    app.post('/boom', async (req) => { (req.body.xml as any).trim(); });
    app.use(errorHandler);
    const spy = jest.spyOn(console, 'error').mockImplementation(() => undefined);
    try {
      await withServer(app, async (base) => {
        const res = await fetch(`${base}/boom`, { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify({ xml: 5 }) });
        expect(res.status).toBe(500);
        const body: any = await res.json();
        expect(body.success).toBe(false);
        expect(body.message).toBe('Erro interno no servidor. Tente novamente.');
      });
    } finally {
      spy.mockRestore();
    }
  });
});

describe('DANFE: XML', () => {
  it('XML com DOCTYPE (entidades) é recusado com 400', () => {
    const xml = '<?xml version="1.0"?><!DOCTYPE a [<!ENTITY x "xxxxxxxx">]><nfeProc><NFe><infNFe Id="NFe1">&x;</infNFe></NFe></nfeProc>';
    expect(() => DanfeService.parseNfeXml(xml)).toThrow(expect.objectContaining({ status: 400, message: 'XML inválido ou mal-formado.' }));
  });

  it('valor que não é texto é recusado com 400', () => {
    expect(() => DanfeService.parseNfeXml(5 as any)).toThrow(expect.objectContaining({ status: 400 }));
  });
});

describe('anexos', () => {
  it('nome do arquivo: latin1 do multer volta a ser UTF-8', () => {
    const doMulter = Buffer.from('Relatório.pdf', 'utf8').toString('latin1');
    expect(originalNameUtf8(doMulter)).toBe('Relatório.pdf');
    expect(originalNameUtf8('nota.xml')).toBe('nota.xml');
  });

  it('download: nome com acento em filename* e reserva ASCII em filename', () => {
    expect(contentDisposition('Relatório "final".pdf'))
      .toBe(`attachment; filename="Relatorio _final_.pdf"; filename*=UTF-8''Relat%C3%B3rio%20%22final%22.pdf`);
  });

  it('ciclo com id inválido → 404 sem consultar o banco', async () => {
    await expect(AttachmentsService.assertCicloAccess(Number('abc'), 1)).rejects.toMatchObject({ status: 404 });
    await expect(AttachmentsService.assertCicloAccess(0, 1)).rejects.toMatchObject({ status: 404 });
  });

  it('upload em campo errado → 400 (antes era 500)', async () => {
    const app = express();
    app.post('/up', uploadMiddleware as any, (_req, res) => { res.json({ ok: true }); });
    await withServer(app, async (base) => {
      const form = new FormData();
      form.append('arquivo', new Blob(['%PDF-1.4'], { type: 'application/pdf' }), 'a.pdf');
      const res = await fetch(`${base}/up`, { method: 'POST', body: form });
      expect(res.status).toBe(400);
      const body: any = await res.json();
      expect(body.message).toBe('Envie um único arquivo no campo "file".');
      expect(body.error).toMatchObject({ code: 'VALIDATION_ERROR', details: [{ field: 'file', message: 'Envie um único arquivo no campo "file".' }] });
    });
  });
});

describe('eventos de domínio por entidade', () => {
  it('id que não é número → lista vazia, sem ir ao banco', async () => {
    const json = jest.fn();
    const res: any = { status: jest.fn(() => res), json, locals: {} };
    const req: any = { params: { aggregateType: 'ciclo', aggregateId: 'abc' }, activeBusinessUnitId: 1, operationalScope: { isGlobalBuAccess: true, allowedProjectIds: [] } };
    await DomainEventsController.getByAggregate(req, res);
    expect(res.status).toHaveBeenCalledWith(200);
    expect(json.mock.calls[0][0]).toMatchObject({ success: true, data: [] });
  });
});
