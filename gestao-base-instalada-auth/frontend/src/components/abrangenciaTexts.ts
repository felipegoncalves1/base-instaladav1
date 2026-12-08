/** Abrangência do vínculo (AJ-USR-02): GLOBAL_BU = "Todos os Projetos da empresa"; PROJECT_RESTRICTED = "Projetos selecionados". */
export type AccessMode = 'GLOBAL_BU' | 'PROJECT_RESTRICTED';

/** Textos da abrangência do vínculo do usuário com a empresa (AJ-USR-02). */
export const ABRANGENCIA_TEXTS = {
  legenda: 'Abrangência',
  todos: 'Todos os Projetos da empresa',
  selecionados: 'Projetos selecionados',
  obrigatoria: 'Escolha a abrangência: Todos os Projetos da empresa ou Projetos selecionados.',
  semProjeto: 'Selecione ao menos um Projeto ou escolha Todos os Projetos da empresa.',
  indefinida: 'Abrangência não definida: o usuário não vê nenhum Projeto desta empresa até você escolher.',
} as const;
