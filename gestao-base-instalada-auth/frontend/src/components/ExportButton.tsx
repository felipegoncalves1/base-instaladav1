import React, { useRef, useState } from 'react';
import { Download } from 'lucide-react';
import { Button, notify } from './ui';
import { downloadFile } from '../services/fileDownload';
import type { ApiError } from '../services/apiError';

// ─── "Exportar" (.xlsx com os mesmos filtros da tela) ─────────────────────────
// Trava contra clique duplo, mostra "Gerando..." e, se a API recusar (ex.: acima
// de 10.000 linhas), mostra a mensagem dela. Sucesso não gera aviso: o arquivo
// baixado já é a resposta.

export interface ExportButtonProps {
  /** Rota de exportação (ex.: "/v1/ativos/export"). */
  url: string;
  /** Filtros aplicados agora (os mesmos da listagem, sem página). */
  params: Record<string, unknown>;
  /** Nome do arquivo se a API não informar. */
  fileName: string;
  label?: string;
}

const clean = (params: Record<string, unknown>) =>
  Object.fromEntries(Object.entries(params).filter(([, v]) => v !== undefined && v !== null && v !== ''));

export const ExportButton: React.FC<ExportButtonProps> = ({ url, params, fileName, label = 'Exportar' }) => {
  const [busy, setBusy] = useState(false);
  const lock = useRef(false);

  const run = async () => {
    if (lock.current) return;
    lock.current = true;
    setBusy(true);
    try {
      await downloadFile(url, clean(params), fileName);
    } catch (err) {
      notify.error((err as ApiError).message ?? 'Não foi possível gerar o arquivo.');
    } finally {
      lock.current = false;
      setBusy(false);
    }
  };

  return (
    <Button
      variant="ghost"
      size="sm"
      loading={busy}
      loadingText="Gerando..."
      leftIcon={<Download className="h-4 w-4" aria-hidden="true" />}
      onClick={() => void run()}
    >
      {label}
    </Button>
  );
};
