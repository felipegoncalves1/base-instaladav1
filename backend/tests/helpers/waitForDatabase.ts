import db from '../../src/config/db';

/**
 * Waits for the database to be reachable before running integration tests.
 * Retries up to `timeoutMs` with `intervalMs` between attempts.
 * Throws a clear error if the DB is not available within the timeout.
 */
export async function waitForDatabase(
  timeoutMs = 30000,
  intervalMs = 1500
): Promise<void> {
  const deadline = Date.now() + timeoutMs;
  let lastError: Error | null = null;

  while (Date.now() < deadline) {
    try {
      await db.raw('SELECT 1');
      return;
    } catch (err: any) {
      lastError = err;
      await new Promise((res) => setTimeout(res, intervalMs));
    }
  }

  throw new Error(
    `waitForDatabase: banco de dados não respondeu em ${timeoutMs}ms. ` +
    `Verifique a VPN e as variáveis de ambiente (.env.test / DB_HOST). ` +
    `Último erro: ${lastError?.message ?? 'desconhecido'}`
  );
}
