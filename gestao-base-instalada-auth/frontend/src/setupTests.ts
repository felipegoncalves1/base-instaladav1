import '@testing-library/jest-dom';
import { vi } from 'vitest';

// Global mock: prevent FavoritePageButton from calling the real API in all tests
vi.mock('./services/favoritesService', () => ({
  favoritesService: {
    list:   vi.fn().mockResolvedValue([]),
    toggle: vi.fn().mockResolvedValue({ added: false, favorite: null }),
    remove: vi.fn().mockResolvedValue(undefined),
  },
}));
