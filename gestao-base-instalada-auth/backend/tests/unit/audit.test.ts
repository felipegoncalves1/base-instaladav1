import { AuditService } from '../../src/services/AuditService';
import db from '../../src/config/db';

jest.mock('../../src/config/db', () => {
  const mockInsert = jest.fn().mockResolvedValue([1]);
  const mockDb = jest.fn().mockReturnValue({
    insert: mockInsert
  });
  return mockDb;
});

describe('AuditService', () => {
  beforeEach(() => {
    jest.clearAllMocks();
  });

  it('should mask sensitive keys when logging', async () => {
    const mockInsert = (db as any)().insert;

    await AuditService.log({
      action: 'teste_auditoria',
      entity: 'users',
      result: 'SUCCESS',
      oldValues: {
        username: 'felipe',
        password: 'my_super_secret_password',
        nested: {
          token: 'xyz123'
        }
      },
      newValues: {
        username: 'felipe',
        password: 'new_password_abc',
        nested: {
          token: 'abc456'
        }
      }
    });

    expect(mockInsert).toHaveBeenCalledTimes(1);
    const insertArg = mockInsert.mock.calls[0][0];

    const oldVal = JSON.parse(insertArg.old_values);
    const newVal = JSON.parse(insertArg.new_values);

    expect(oldVal.username).toBe('felipe');
    expect(oldVal.password).toBe('***MASKED***');
    expect(oldVal.nested.token).toBe('***MASKED***');

    expect(newVal.username).toBe('felipe');
    expect(newVal.password).toBe('***MASKED***');
    expect(newVal.nested.token).toBe('***MASKED***');
  });

  it('should handle errors gracefully without throwing', async () => {
    const mockInsert = (db as any)().insert;
    mockInsert.mockRejectedValueOnce(new Error('Db connection lost'));

    // Mock console.error to avoid spamming the test output
    const consoleSpy = jest.spyOn(console, 'error').mockImplementation(() => {});

    await expect(
      AuditService.log({
        action: 'teste_falha',
        entity: 'users',
        result: 'ERROR'
      })
    ).resolves.not.toThrow();

    expect(consoleSpy).toHaveBeenCalled();
    consoleSpy.mockRestore();
  });
});
