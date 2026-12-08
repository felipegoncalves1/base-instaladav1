import type { MenuColor, MenuLayout, ThemePreference } from '../../theme/appearance';

// ─── Textos do perfil: menu da conta, Preferências e Foto do perfil ─────────

export const ACCOUNT_MENU_TEXTS = {
  photo: 'Foto do perfil',
  preferences: 'Preferências',
  changePassword: 'Alterar senha',
  logout: 'Encerrar sessão',
  context: 'Trocar empresa ou Projeto',
  trigger: (name: string) => `Menu da conta: ${name}`,
} as const;

/** Troca de senha: janela "Alterar senha" e etapa "Defina sua nova senha" do primeiro acesso. */
export const CHANGE_PASSWORD_TEXTS = {
  title: 'Alterar senha',
  help: 'Ao salvar, as outras sessões abertas com a sua conta são encerradas. Esta continua aberta.',
  currentPassword: 'Senha atual',
  newPassword: 'Nova senha',
  confirmPassword: 'Confirmar nova senha',
  confirmHelp: 'Digite a nova senha mais uma vez.',
  showCurrent: 'Mostrar senha atual',
  showNew: 'Mostrar nova senha',
  showConfirm: 'Mostrar confirmação da nova senha',
  rulesTitle: 'A nova senha precisa ter:',
  met: 'Atendido: ',
  pending: 'Pendente: ',
  save: 'Alterar senha',
  saving: 'Salvando...',
  cancel: 'Cancelar',
  saved: 'Senha alterada. As outras sessões abertas com a sua conta foram encerradas.',
  error: 'Não foi possível alterar a senha.',
  requiredCurrent: 'Informe a senha atual.',
  requiredNew: 'Informe a nova senha.',
  requiredConfirm: 'Confirme a nova senha.',
  mismatch: 'As senhas não coincidem.',
  sameAsCurrent: 'A nova senha deve ser diferente da atual.',
  tooLong: (max: number) => `A nova senha pode ter no máximo ${max} caracteres.`,
  // Primeiro acesso (senha provisória)
  requiredTitle: 'Defina sua nova senha',
  requiredHelp: 'Sua senha atual é provisória. Para entrar no sistema, crie uma senha só sua.',
  requiredAccount: (login: string) => `Conta: ${login}`,
  requiredSubmit: 'Salvar e entrar',
  requiredBack: 'Voltar para o login',
  requiredError: 'Não foi possível definir a nova senha.',
  requiredSaved: 'Nova senha definida.',
} as const;

export const PREFERENCES_TEXTS = {
  title: 'Preferências',
  help: 'As preferências ficam na sua conta e valem em qualquer navegador.',
  menuLayout: 'Posição do menu',
  theme: 'Tema',
  menuColor: 'Cor do menu',
  save: 'Salvar',
  cancel: 'Cancelar',
  saved: 'Preferências salvas.',
  error: 'Não foi possível salvar as preferências.',
} as const;

export interface ChoiceOption<T extends string> {
  value: T;
  label: string;
  description: string;
}

export const MENU_LAYOUT_OPTIONS: ChoiceOption<MenuLayout>[] = [
  { value: 'side', label: 'Menu lateral', description: 'Grupos e telas à esquerda; recolha com "Recolher" ou Ctrl+[. Padrão.' },
  { value: 'top', label: 'Menu no topo', description: 'Grupos na barra superior, com toda a largura para as telas.' },
];

export const THEME_OPTIONS: ChoiceOption<ThemePreference>[] = [
  { value: 'light', label: 'Claro', description: 'Fundo claro. Padrão.' },
  { value: 'dark', label: 'Escuro', description: 'Fundo escuro, para ambientes com pouca luz.' },
  { value: 'system', label: 'Seguir o sistema', description: 'Claro ou escuro conforme o seu computador ou celular.' },
];

export const MENU_COLOR_OPTIONS: ChoiceOption<MenuColor>[] = [
  { value: 'verde', label: 'Verde (padrão)', description: 'Verde Techub. Padrão.' },
  { value: 'grafite', label: 'Grafite', description: 'Cinza-escuro neutro.' },
  { value: 'azul', label: 'Azul-marinho', description: 'Azul-escuro.' },
  { value: 'petroleo', label: 'Petróleo', description: 'Verde-azulado escuro.' },
];

export const PHOTO_TEXTS = {
  title: 'Foto do perfil',
  help: 'A foto aparece no seu avatar, no menu. Ela fica na sua conta e vale em qualquer navegador.',
  noPhoto: 'Sem foto: o avatar mostra a inicial do seu nome.',
  hasPhoto: 'Foto atual.',
  drop: 'Arraste a imagem para cá ou clique para escolher',
  dropHint: 'JPG, PNG ou WebP, até 10 MB. A imagem é recortada e reduzida antes do envio.',
  chooseOther: 'Escolher outra imagem',
  cropLabel: 'Área da foto: arraste a imagem ou use as setas para posicionar; + e − aproximam.',
  zoom: 'Zoom',
  preview: 'Pré-visualização',
  save: 'Salvar foto',
  remove: 'Remover foto',
  saved: 'Foto do perfil salva.',
  removed: 'Foto do perfil removida.',
  removeConfirmTitle: 'Remover foto do perfil',
  removeConfirmText: 'O avatar volta a mostrar a inicial do seu nome.',
  removeConfirmDescription: 'Você pode enviar outra foto quando quiser.',
  invalidType: 'Escolha uma imagem JPG, PNG ou WebP.',
  tooLarge: 'A imagem deve ter no máximo 10 MB.',
  unreadable: 'Não foi possível abrir a imagem. Escolha outro arquivo.',
  notPrepared: 'Não foi possível preparar a imagem neste navegador. Tente outra imagem ou outro navegador.',
  saveError: 'Não foi possível salvar a foto.',
  removeError: 'Não foi possível remover a foto.',
} as const;
