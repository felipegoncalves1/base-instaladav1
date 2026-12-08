import { formatCnpj, isCnpjFormat, isValidCnpj, normalizeCnpj } from '../utils/cnpj';
import { sendServiceError } from '../api/utils/response';
import { fieldError } from '../api/errors/AppError';

describe('CNPJ numérico e alfanumérico', () => {
  it('normaliza pontuação e caixa', () => {
    expect(normalizeCnpj('12.abc.345/01de-35')).toBe('12ABC34501DE35');
  });

  it('aceita o exemplo alfanumérico da Receita e os numéricos de sempre', () => {
    expect(isValidCnpj('12.ABC.345/01DE-35')).toBe(true);
    expect(isValidCnpj('11.222.333/0001-81')).toBe(true);
  });

  it('recusa DV errado, letras nos dígitos finais e sequência repetida', () => {
    expect(isValidCnpj('11.222.333/0001-80')).toBe(false);
    expect(isCnpjFormat('12ABC34501DEAB')).toBe(false);
    expect(isValidCnpj('00000000000000')).toBe(false);
  });

  it('formata com máscara; fora do formato volta como veio', () => {
    expect(formatCnpj('12abc34501de35')).toBe('12.ABC.345/01DE-35');
    expect(formatCnpj('123')).toBe('123');
  });
});

describe('sendServiceError', () => {
  function fakeRes() {
    const res: any = { locals: {} };
    res.status = jest.fn(() => res);
    res.json = jest.fn(() => res);
    return res;
  }

  it('repassa status e campo do service', () => {
    const res = fakeRes();
    sendServiceError(res, Object.assign(new Error('CNPJ é obrigatório.'), { status: 400, field: 'cnpj' }), 'Erro.');
    expect(res.status).toHaveBeenCalledWith(400);
    const body = res.json.mock.calls[0][0];
    expect(body.error).toEqual({ code: 'VALIDATION_ERROR', message: 'CNPJ é obrigatório.', details: [{ field: 'cnpj', message: 'CNPJ é obrigatório.' }] });
  });

  it('AppError de campo mantém os detalhes e o código', () => {
    const res = fakeRes();
    sendServiceError(res, fieldError('numero_serie', 'Já cadastrado.', 409, 'DUPLICATE'), 'Erro.');
    expect(res.status).toHaveBeenCalledWith(409);
    expect(res.json.mock.calls[0][0].error.code).toBe('DUPLICATE');
    expect(res.json.mock.calls[0][0].error.details).toEqual([{ field: 'numero_serie', message: 'Já cadastrado.' }]);
  });

  it('erro do banco não vaza o texto técnico', () => {
    const res = fakeRes();
    const spy = jest.spyOn(console, 'error').mockImplementation(() => undefined);
    sendServiceError(res, Object.assign(new Error("Unknown column 'x' in 'field list'"), { code: 'ER_BAD_FIELD_ERROR', sqlMessage: 'x' }), 'Erro ao salvar.');
    spy.mockRestore();
    expect(res.status).toHaveBeenCalledWith(500);
    expect(res.json.mock.calls[0][0].error).toEqual({ code: 'INTERNAL_ERROR', message: 'Erro ao salvar.', details: [] });
  });

  it('sem status no erro usa o padrão informado (rotas antigas: 400)', () => {
    const res = fakeRes();
    sendServiceError(res, new Error('Regra violada.'), 'Erro.', 400);
    expect(res.status).toHaveBeenCalledWith(400);
  });
});
