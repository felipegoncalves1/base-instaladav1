import userEvent from '@testing-library/user-event';

/**
 * Interação como a de uma pessoa (foco, teclado, clique com ponteiro) — padrão
 * para testes NOVOS. Os testes antigos com fireEvent migram aos poucos.
 * `delay: null` deixa a digitação instantânea (suíte rápida).
 *
 *   const user = setupUser();
 *   await user.tab();
 *   await user.keyboard('{Enter}');
 */
export function setupUser() {
  return userEvent.setup({ delay: null });
}
