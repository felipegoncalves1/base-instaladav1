import api from './api';

/** Aprovação de cadastros de usuários. */
export const approvalService = {
  listPending: () => api.get('/v1/admin/approval/pending'),
};
