import api from './api';

/** Tela Início: resumo da BU ativa. */
export const homeService = {
  get: () => api.get('/v1/home'),
};
