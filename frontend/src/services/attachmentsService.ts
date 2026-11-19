import api from './api';

export const ATTACHMENT_CATEGORIES = ['NF_XML', 'NF_PDF', 'CARTA', 'COMPROVANTE', 'OUTRO'] as const;
export type AttachmentCategory = typeof ATTACHMENT_CATEGORIES[number];

export const CATEGORY_LABELS: Record<AttachmentCategory, string> = {
  NF_XML:      'XML da NF',
  NF_PDF:      'PDF da NF',
  CARTA:       'Carta',
  COMPROVANTE: 'Comprovante',
  OUTRO:       'Outro',
};

export interface Attachment {
  id: number;
  category: AttachmentCategory;
  original_file_name: string;
  mime_type: string;
  size_bytes: number;
  uploaded_at: string;
  uploaded_by_name: string | null;
  checksum: string | null;
}

interface ListResponse { success: boolean; data: Attachment[]; }
interface UploadResponse { success: boolean; data: Attachment; }

export const attachmentsService = {
  list: (cicloId: number, category?: AttachmentCategory) =>
    api.get<ListResponse>(`/v1/base-instalada/${cicloId}/attachments`, {
      params: category ? { category } : {},
    }),

  upload: (cicloId: number, file: File, category: AttachmentCategory) => {
    const form = new FormData();
    form.append('file', file);
    form.append('category', category);
    return api.post<UploadResponse>(`/v1/base-instalada/${cicloId}/attachments`, form, {
      headers: { 'Content-Type': 'multipart/form-data' },
    });
  },

  downloadUrl: (cicloId: number, id: number) =>
    `/api/v1/base-instalada/${cicloId}/attachments/${id}/download`,

  remove: (cicloId: number, id: number) =>
    api.delete(`/v1/base-instalada/${cicloId}/attachments/${id}`),
};
