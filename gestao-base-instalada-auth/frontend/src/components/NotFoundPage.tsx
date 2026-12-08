import React from 'react';
import { Link } from 'react-router-dom';
import { Home } from 'lucide-react';
import { NotFoundState } from './ui/States';
import { Button } from './ui/Button';
import { useDocumentTitle } from '../hooks/useDocumentTitle';

/**
 * Rota inexistente (UX-024): mostra "Página não encontrada" com saída para a
 * Início, mantendo na barra de endereço a URL digitada.
 */
export const NotFoundPage: React.FC = () => {
  useDocumentTitle('Página não encontrada', 1);
  return (
    <div className="rounded-xl border border-slate-200 bg-white">
      <NotFoundState
        description="O endereço acessado não existe ou mudou de lugar. Confira o link ou volte para a página inicial."
        action={
          <Button asChild>
            <Link to="/">
              <Home className="h-4 w-4" aria-hidden="true" />
              Voltar ao início
            </Link>
          </Button>
        }
      />
    </div>
  );
};
