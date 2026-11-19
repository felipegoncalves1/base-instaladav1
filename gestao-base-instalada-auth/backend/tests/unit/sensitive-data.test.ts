import { MASKED_VALUE, sanitizePayload } from '../../src/utils/sensitiveData';

describe('sanitizePayload', () => {
  it('masks authorization and password recursively', () => {
    const result = sanitizePayload({
      authorization: 'Bearer abc',
      nested: {
        password: '123456',
      },
    }) as any;

    expect(result.authorization).toBe(MASKED_VALUE);
    expect(result.nested.password).toBe(MASKED_VALUE);
  });

  it('masks token in nested objects', () => {
    const result = sanitizePayload({
      outer: {
        inner: {
          token: 'secret-token',
        },
      },
    }) as any;

    expect(result.outer.inner.token).toBe(MASKED_VALUE);
  });

  it('masks inline api keys in text summaries', () => {
    const result = sanitizePayload('api_key=12345 authorization=Bearer abc');
    expect(result).toContain(`api_key=${MASKED_VALUE}`);
    expect(result).toContain(`authorization=${MASKED_VALUE}`);
  });
});
