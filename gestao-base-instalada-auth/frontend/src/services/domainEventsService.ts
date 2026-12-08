import api from './api';

/** Eventos de domínio (auditoria de integração). */
export const domainEventsService = {
  list: (params: Record<string, unknown>) => api.get('/v1/domain-events', { params }),
  getById: (id: number | string) => api.get(`/v1/domain-events/${id}`),
};
