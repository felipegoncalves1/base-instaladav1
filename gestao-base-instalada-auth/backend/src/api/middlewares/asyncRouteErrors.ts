/**
 * Express 4 não captura a rejeição de handlers `async`: um erro fora do `try`
 * (ex.: `xml.trim()` com `{"xml": 5}` no DANFE) virava exceção não tratada e o
 * `process.exit(1)` de index.ts derrubava a API para todo mundo.
 *
 * Aqui a promessa devolvida por qualquer handler/middleware é ligada ao `next(err)`,
 * levando o erro ao `errorHandler` (500 genérico, sem detalhe técnico). Mesmo
 * mecanismo do pacote express-async-errors, sem a dependência.
 */
// eslint-disable-next-line @typescript-eslint/no-var-requires
const Layer = require('express/lib/router/layer');

let installed = false;

export function installAsyncRouteErrors(): void {
  if (installed) return;
  installed = true;

  const original = Layer.prototype.handle_request;
  Layer.prototype.handle_request = function handle(this: any, req: any, res: any, next: (err?: unknown) => void) {
    const fn = this.handle;
    // Middleware de erro (4 argumentos): comportamento original do Express.
    if (typeof fn !== 'function' || fn.length > 3) return original.call(this, req, res, next);
    try {
      const result = fn(req, res, next);
      if (result && typeof result.then === 'function' && typeof result.catch === 'function') {
        result.catch((err: unknown) => next(err ?? new Error('Falha no processamento da requisição.')));
      }
    } catch (err) {
      next(err);
    }
  };
}
