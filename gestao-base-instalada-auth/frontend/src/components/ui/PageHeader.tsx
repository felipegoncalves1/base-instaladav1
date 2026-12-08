import React from 'react';
import { Link, useLocation } from 'react-router-dom';
import { ArrowLeft, ChevronRight } from 'lucide-react';
import { cn } from '../../lib/utils';
import { useDocumentTitle } from '../../hooks/useDocumentTitle';
import { RETURN_STATE, previousVisit } from '../../navigation/backNavigation';
import { getRouteMeta } from '../../layouts/navigation';

export interface BreadcrumbItem {
  label: string;
  /** Rota do item; o último item (página atual) não precisa. */
  to?: string;
}

export interface PageHeaderProps {
  /** Título da página — vira o único h1 e o título da aba ("<Título> · Gestão Base Instalada"). */
  title: React.ReactNode;
  /** Título da aba quando `title` não é texto simples. */
  documentTitle?: string;
  /** Frase curta abaixo do título. */
  description?: React.ReactNode;
  /** Ações à direita. Regra: no máximo UMA ação primária (Button variant="primary"). */
  actions?: React.ReactNode;
  /** Elementos ao lado do título (ex.: <FavoritePageButton/>, <StatusBadge/>). */
  meta?: React.ReactNode;
  /** Trilha clicável acima do título (opcional). */
  breadcrumbs?: BreadcrumbItem[];
  /** Link de volta para a rota-mãe (ex.: { to: '/ativos', label: 'Voltar para Ativos' }). */
  back?: { to: string; label: string };
  className?: string;
}

/**
 * "Voltar" leva à tela de ORIGEM como ela estava (endereço completo, com filtros),
 * quando se sabe de onde a pessoa veio; senão, à rota-mãe informada em `back`.
 * Origem na mesma rota-mãe mantém o rótulo; origem em outra tela usa o nome dela.
 */
function resolveBackLink(back: { to: string; label: string }, currentPath: string): { to: string; label: string } {
  const origin = previousVisit(currentPath);
  if (!origin) return back;
  const backPath = back.to.split('?')[0];
  if (origin.path === backPath) return { to: origin.url, label: back.label };
  const meta = getRouteMeta(origin.path);
  if (meta.title === 'Página não encontrada') return back;
  return { to: origin.url, label: `Voltar para ${meta.title}` };
}

const BackLink: React.FC<{ back: { to: string; label: string } }> = ({ back }) => {
  const { pathname } = useLocation();
  const link = resolveBackLink(back, pathname);
  return (
    <Link
      to={link.to}
      state={RETURN_STATE}
      className="inline-flex w-fit items-center gap-1.5 rounded-md text-sm font-medium text-slate-600 hover:text-slate-900"
    >
      <ArrowLeft className="h-4 w-4" aria-hidden="true" />
      {link.label}
    </Link>
  );
};

/** Cabeçalho padrão de página (UX-003, UX-032): h1 único, descrição e ações. */
export const PageHeader: React.FC<PageHeaderProps> = ({
  title,
  documentTitle,
  description,
  actions,
  meta,
  breadcrumbs,
  back,
  className,
}) => {
  useDocumentTitle(documentTitle ?? (typeof title === 'string' ? title : null), 1);

  return (
    <header className={cn('flex flex-col gap-3', className)}>
      {back && <BackLink back={back} />}
      {breadcrumbs && breadcrumbs.length > 0 && (
        <nav aria-label="Trilha de navegação">
          <ol className="flex flex-wrap items-center gap-1 text-sm text-slate-600">
            {breadcrumbs.map((item, index) => {
              const isLast = index === breadcrumbs.length - 1;
              return (
                <li key={`${item.label}-${index}`} className="flex items-center gap-1">
                  {item.to && !isLast ? (
                    <Link to={item.to} className="rounded hover:text-slate-900 hover:underline">{item.label}</Link>
                  ) : (
                    <span aria-current={isLast ? 'page' : undefined} className={isLast ? 'font-medium text-slate-800' : undefined}>
                      {item.label}
                    </span>
                  )}
                  {!isLast && <ChevronRight className="h-3.5 w-3.5 text-slate-400" aria-hidden="true" />}
                </li>
              );
            })}
          </ol>
        </nav>
      )}
      <div className="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
        <div className="min-w-0">
          <div className="flex flex-wrap items-center gap-2">
            <h1 className="text-2xl font-semibold leading-tight text-slate-900">{title}</h1>
            {meta}
          </div>
          {description && <p className="mt-1 max-w-3xl text-sm text-slate-600">{description}</p>}
        </div>
        {actions && <div className="flex flex-shrink-0 flex-wrap items-center gap-2">{actions}</div>}
      </div>
    </header>
  );
};
