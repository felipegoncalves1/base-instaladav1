/**
 * Erro da API tipado (services/apiError) e aplicado ao formulário (applyApiErrors):
 * a mensagem vai para o campo, entra no resumo e o foco vai para o primeiro.
 */
import { describe, expect, it } from 'vitest';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { z } from 'zod';
import { API_MESSAGES, toApiError } from '../services/apiError';
import { Form, FormErrorSummary, FormField, FormRootError, applyApiErrors, useZodForm } from '../components/ui';
import { normalizeErrorPayload } from '../services/api';

/** Erro como o axios entrega depois do interceptor (payload achatado). */
function axiosError(status: number, body: Record<string, unknown>) {
  return { response: { status, data: normalizeErrorPayload(body) }, request: {} };
}

const recusa = (code: string, message: string, details: unknown[] = []) =>
  ({ success: false, error: { code, message, details }, message, metadata: { requestId: 'req-1' } });

describe('toApiError', () => {
  it('sem resposta: erro de rede com mensagem própria', () => {
    const e = toApiError({ request: {}, code: 'ERR_NETWORK' }, 'x');
    expect(e.kind).toBe('network');
    expect(e.message).toBe(API_MESSAGES.network);
  });

  it('400 com detalhes: erros por campo e o código da API', () => {
    const e = toApiError(axiosError(400, recusa('VALIDATION_ERROR', 'CNPJ é obrigatório.', [{ field: 'cnpj', message: 'CNPJ é obrigatório.' }])));
    expect(e.kind).toBe('validation');
    expect(e.code).toBe('VALIDATION_ERROR');
    expect(e.fieldErrors).toEqual({ cnpj: 'CNPJ é obrigatório.' });
    expect(e.requestId).toBe('req-1');
  });

  it('409 CONCURRENCY_CONFLICT vira "concurrency"; 409 comum é "conflict"', () => {
    expect(toApiError(axiosError(409, recusa('CONCURRENCY_CONFLICT', 'Alterado por outra pessoa.'))).kind).toBe('concurrency');
    expect(toApiError(axiosError(409, recusa('CONFLICT', 'Já existe.'))).kind).toBe('conflict');
  });

  it('500 sem mensagem: texto padrão, nunca técnico', () => {
    expect(toApiError({ response: { status: 500, data: {} } }, 'x').message).toBe(API_MESSAGES.server);
  });
});

const schema = z.object({ nome: z.string(), cnpj: z.string() });

function TestForm({ error }: { error: unknown }) {
  const form = useZodForm(schema, { defaultValues: { nome: 'Acme', cnpj: '' } });
  return (
    <Form form={form} onSubmit={() => { applyApiErrors(form, error, 'Não foi possível salvar.'); }}>
      <FormRootError />
      <FormErrorSummary />
      <FormField name="nome" label="Nome">{f => <input {...f} />}</FormField>
      <FormField name="cnpj" label="CNPJ">{f => <input {...f} />}</FormField>
      <button type="submit">Salvar</button>
    </Form>
  );
}

describe('applyApiErrors', () => {
  it('põe a mensagem no campo, no resumo e foca o campo', async () => {
    const err = axiosError(400, recusa('VALIDATION_ERROR', 'CNPJ inválido: os dígitos verificadores não conferem.', [
      { field: 'cnpj', message: 'CNPJ inválido: os dígitos verificadores não conferem.' },
    ]));
    render(<TestForm error={err} />);
    fireEvent.click(screen.getByRole('button', { name: 'Salvar' }));

    const cnpj = screen.getByLabelText('CNPJ');
    await waitFor(() => expect(cnpj).toHaveAttribute('aria-invalid', 'true'));
    expect(cnpj).toHaveAccessibleDescription(/dígitos verificadores não conferem/);
    expect(screen.getByText('1 campo precisa de atenção')).toBeInTheDocument();
    await waitFor(() => expect(cnpj).toHaveFocus());
    // Tudo foi para o campo: sem erro geral repetido
    expect(screen.getAllByRole('alert')).toHaveLength(1);
  });

  it('campo que o formulário não tem e recusa sem campo viram o erro geral', async () => {
    const err = axiosError(409, recusa('CONFLICT', 'Vínculo já existe.', [{ field: 'projetoIds', message: 'Projeto já vinculado.' }]));
    render(<TestForm error={err} />);
    fireEvent.click(screen.getByRole('button', { name: 'Salvar' }));
    expect(await screen.findByText('Projeto já vinculado.')).toBeInTheDocument();
  });

  it('falha de rede vira o erro geral com a mensagem padrão', async () => {
    render(<TestForm error={{ request: {}, code: 'ERR_NETWORK' }} />);
    fireEvent.click(screen.getByRole('button', { name: 'Salvar' }));
    expect(await screen.findByText(API_MESSAGES.network)).toBeInTheDocument();
  });
});
