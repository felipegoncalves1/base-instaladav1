import crypto from 'crypto';
import { hashRefreshToken } from '../services/AuthService';

describe('hash do refresh token', () => {
  it('cobre o token inteiro: tokens que só diferem depois do byte 72 têm hashes diferentes', () => {
    const prefixo = 'eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.'.padEnd(80, 'x');
    expect(hashRefreshToken(`${prefixo}AAAA`)).not.toBe(hashRefreshToken(`${prefixo}BBBB`));
  });

  it('formato estável "sha256:<hex>" (o backend .NET usa o mesmo)', () => {
    const token = 'abc.def.ghi';
    const esperado = `sha256:${crypto.createHash('sha256').update(token, 'utf8').digest('hex')}`;
    expect(hashRefreshToken(token)).toBe(esperado);
    expect(hashRefreshToken(token)).toMatch(/^sha256:[0-9a-f]{64}$/);
  });

  it('determinístico (permite buscar direto no banco)', () => {
    expect(hashRefreshToken('x')).toBe(hashRefreshToken('x'));
  });
});
