import '@testing-library/jest-dom';
import { configure } from '@testing-library/react';
import { vi } from 'vitest';

// Com a suíte inteira em paralelo, telas grandes passam de 1 s para renderizar;
// o padrão de 1 s do findBy/waitFor gerava falhas que não se repetem isoladas.
configure({ asyncUtilTimeout: 5000 });

// Global mock: prevent FavoritePageButton from calling the real API in all tests
vi.mock('./services/favoritesService', () => ({
  favoritesService: {
    list:   vi.fn().mockResolvedValue([]),
    toggle: vi.fn().mockResolvedValue({ added: false, favorite: null }),
    remove: vi.fn().mockResolvedValue(undefined),
  },
}));

// ─── APIs de navegador ausentes no jsdom (usadas por Radix UI e cmdk) ───────
if (typeof window !== 'undefined') {
  if (!('ResizeObserver' in window)) {
    class ResizeObserverStub {
      observe() {}
      unobserve() {}
      disconnect() {}
    }
    (window as any).ResizeObserver = ResizeObserverStub;
    (globalThis as any).ResizeObserver = ResizeObserverStub;
  }
  if (!Element.prototype.scrollIntoView) {
    Element.prototype.scrollIntoView = function scrollIntoView() {};
  }
  if (!Element.prototype.hasPointerCapture) {
    Element.prototype.hasPointerCapture = () => false;
  }
  if (!Element.prototype.releasePointerCapture) {
    Element.prototype.releasePointerCapture = () => {};
  }
  if (!Element.prototype.setPointerCapture) {
    Element.prototype.setPointerCapture = () => {};
  }
}
