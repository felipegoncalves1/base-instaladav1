/**
 * favorites.test.ts
 * Tests for FavoritesService and favorites endpoints
 */
import db from '../src/config/db';
import { FavoritesService } from '../src/services/FavoritesService';
import type { EffectivePermission } from '../src/services/UserService';

jest.setTimeout(30000);

// ─── Fixtures ─────────────────────────────────────────────────────────────────

let testUserId: number;
let testUserId2: number;

const PERMS_WITH_BASE: EffectivePermission[] = [
  { module_name: 'base_instalada', description: null, can_create: true, can_read: true, can_update: true, can_delete: false },
  { module_name: 'dashboard',      description: null, can_create: false, can_read: true, can_update: false, can_delete: false },
];

const PERMS_EMPTY: EffectivePermission[] = [];

beforeAll(async () => {
  await db('users').where('login', 'fav_test_u1').del().catch(() => {});
  await db('users').where('login', 'fav_test_u2').del().catch(() => {});

  [testUserId]  = await db('users').insert({ login: 'fav_test_u1', name: 'Fav Test 1', email: 'fav1@t.com', auth_type: 'local', status: 'ATIVO', password_hash: 'x' });
  [testUserId2] = await db('users').insert({ login: 'fav_test_u2', name: 'Fav Test 2', email: 'fav2@t.com', auth_type: 'local', status: 'ATIVO', password_hash: 'x' });
});

afterAll(async () => {
  await db('user_favorites').where({ user_id: testUserId }).del().catch(() => {});
  await db('user_favorites').where({ user_id: testUserId2 }).del().catch(() => {});
  await db('users').where({ id: testUserId }).del().catch(() => {});
  await db('users').where({ id: testUserId2 }).del().catch(() => {});
  await db.destroy();
});

// ─── list ─────────────────────────────────────────────────────────────────────

describe('FavoritesService.list', () => {
  test('retorna array vazio quando sem favoritos', async () => {
    const result = await FavoritesService.list(testUserId, PERMS_WITH_BASE);
    expect(Array.isArray(result)).toBe(true);
  });

  test('não retorna favorito sem permissão de leitura no módulo', async () => {
    // Add a favorite for a module the user has no permission for
    await db('user_favorites').insert({
      user_id: testUserId, type: 'MENU', key: 'ativos', label: 'Ativos',
      route: '/ativos', icon: 'hard-drive', module_name: 'ativos', sort_order: 0, is_active: true,
    });

    // List with permissions that don't include 'ativos'
    const result = await FavoritesService.list(testUserId, PERMS_WITH_BASE);
    expect(result.find(f => f.key === 'ativos')).toBeUndefined();

    // Cleanup
    await db('user_favorites').where({ user_id: testUserId, key: 'ativos' }).del();
  });

  test('retorna favorito quando tem permissão', async () => {
    await db('user_favorites').insert({
      user_id: testUserId, type: 'MENU', key: 'dashboard', label: 'Dashboard',
      route: '/dashboard', icon: 'layout-dashboard', module_name: 'dashboard', sort_order: 0, is_active: true,
    });

    const result = await FavoritesService.list(testUserId, PERMS_WITH_BASE);
    expect(result.find(f => f.key === 'dashboard')).toBeDefined();

    await db('user_favorites').where({ user_id: testUserId, key: 'dashboard' }).del();
  });

  test('favoritos são por usuário — não vaza entre usuários', async () => {
    await db('user_favorites').insert({
      user_id: testUserId, type: 'MENU', key: 'base_instalada', label: 'Base',
      route: '/base-instalada', module_name: 'base_instalada', sort_order: 0, is_active: true,
    });

    const resultUser2 = await FavoritesService.list(testUserId2, PERMS_WITH_BASE);
    expect(resultUser2.find(f => f.key === 'base_instalada' && f.module_name === 'base_instalada')).toBeUndefined();

    await db('user_favorites').where({ user_id: testUserId, key: 'base_instalada' }).del();
  });
});

// ─── toggle ───────────────────────────────────────────────────────────────────

describe('FavoritesService.toggle — adicionar', () => {
  afterEach(async () => {
    await db('user_favorites').where({ user_id: testUserId }).del().catch(() => {});
  });

  test('adiciona favorito quando não existe', async () => {
    const result = await FavoritesService.toggle(
      testUserId,
      { type: 'MENU', key: 'base_instalada', label: 'Base Instalada', route: '/base-instalada', moduleName: 'base_instalada' },
      PERMS_WITH_BASE, testUserId
    );
    expect(result.added).toBe(true);
    expect(result.favorite).not.toBeNull();
    expect(result.favorite?.key).toBe('base_instalada');
  });

  test('remove favorito quando já existe', async () => {
    // First add
    await FavoritesService.toggle(
      testUserId,
      { type: 'MENU', key: 'base_instalada', label: 'Base Instalada', route: '/base-instalada', moduleName: 'base_instalada' },
      PERMS_WITH_BASE, testUserId
    );
    // Then toggle again to remove
    const result = await FavoritesService.toggle(
      testUserId,
      { type: 'MENU', key: 'base_instalada', label: 'Base Instalada', route: '/base-instalada', moduleName: 'base_instalada' },
      PERMS_WITH_BASE, testUserId
    );
    expect(result.added).toBe(false);
    expect(result.favorite).toBeNull();
  });

  test('rejeita favorito sem permissão de leitura (403)', async () => {
    await expect(
      FavoritesService.toggle(
        testUserId,
        { type: 'MENU', key: 'ativos', label: 'Ativos', route: '/ativos', moduleName: 'ativos' },
        PERMS_EMPTY, testUserId
      )
    ).rejects.toMatchObject({ status: 403 });
  });

  test('não permite duplicidade ativa para mesmo user+type+key', async () => {
    // Add once
    await FavoritesService.toggle(
      testUserId,
      { type: 'MENU', key: 'dashboard', label: 'Dashboard', route: '/dashboard', moduleName: 'dashboard' },
      PERMS_WITH_BASE, testUserId
    );
    // Second add should REMOVE (toggle), not create duplicate
    const result = await FavoritesService.toggle(
      testUserId,
      { type: 'MENU', key: 'dashboard', label: 'Dashboard', route: '/dashboard', moduleName: 'dashboard' },
      PERMS_WITH_BASE, testUserId
    );
    expect(result.added).toBe(false);

    const rows = await db('user_favorites').where({ user_id: testUserId, key: 'dashboard', is_active: true }).whereNull('deleted_at');
    expect(rows.length).toBe(0);
  });
});

// ─── remove ───────────────────────────────────────────────────────────────────

describe('FavoritesService.remove', () => {
  test('remove favorito por id', async () => {
    const { favorite } = await FavoritesService.toggle(
      testUserId,
      { type: 'MENU', key: 'base_instalada', label: 'Base Instalada', route: '/base-instalada', moduleName: 'base_instalada' },
      PERMS_WITH_BASE, testUserId
    );

    expect(favorite).not.toBeNull();
    await FavoritesService.remove(testUserId, favorite!.id, testUserId);

    const row = await db('user_favorites').where({ id: favorite!.id }).first();
    expect(row?.is_active).toBeFalsy();
    expect(row?.deleted_at).not.toBeNull();
  });

  test('retorna 404 para favorito inexistente', async () => {
    await expect(FavoritesService.remove(testUserId, 999999, testUserId))
      .rejects.toMatchObject({ status: 404 });
  });

  test('não pode remover favorito de outro usuário', async () => {
    const { favorite } = await FavoritesService.toggle(
      testUserId,
      { type: 'MENU', key: 'base_instalada', label: 'Base', route: '/base-instalada', moduleName: 'base_instalada' },
      PERMS_WITH_BASE, testUserId
    );
    await expect(FavoritesService.remove(testUserId2, favorite!.id, testUserId2))
      .rejects.toMatchObject({ status: 404 });

    // Cleanup
    await db('user_favorites').where({ id: favorite!.id }).del();
  });
});

// ─── Module name null ─────────────────────────────────────────────────────────

describe('FavoritesService — module_name null', () => {
  test('favorito com moduleName null sempre aparece na lista', async () => {
    await db('user_favorites').insert({
      user_id: testUserId, type: 'MENU', key: 'no_module', label: 'Sem módulo',
      route: '/alguma-rota', module_name: null, sort_order: 0, is_active: true,
    });

    const result = await FavoritesService.list(testUserId, PERMS_EMPTY);
    expect(result.find(f => f.key === 'no_module')).toBeDefined();

    await db('user_favorites').where({ user_id: testUserId, key: 'no_module' }).del();
  });
});
