/**
 * Design System Techub — tokens.
 *
 * A raiz do documento é 75% (1rem = 12 px, D-06). Por isso a escala de fonte
 * abaixo é definida em rem relativos a 12 px, com piso de 12 px:
 *
 *   classe     rem        px efetivo   line-height   uso
 *   text-xs    1rem       12 px        16 px         metadados, badges, legendas (piso)
 *   text-sm    1.0833rem  13 px        18 px         tabelas densas, campos, botões
 *   text-base  1.1667rem  14 px        20 px         corpo de texto
 *   text-lg    1.3333rem  16 px        22 px         subtítulos, títulos de drawer
 *   text-xl    1.5rem     18 px        24 px         títulos de seção
 *   text-2xl   1.8333rem  22 px        28 px         h1 de página
 *   text-3xl   2.3333rem  28 px        32 px         números de KPI
 *   text-4xl   3rem       36 px        40 px         destaque
 *
 * Tamanhos arbitrários abaixo de 12 px (text-[9px], text-[10px], text-[11px])
 * são proibidos; o index.css ainda força o piso como rede de segurança.
 *
 * Cores (D-07, D-08): um único cinza (slate — `gray` aponta para slate), verde
 * da marca #168a42 só em marca/foco, verde de AÇÃO #137a3a (primary) em botões
 * e links, cor só para status (success/warning/danger/info/neutral).
 */
const px = (value) => `${value / 12}rem`;

/**
 * Cor vinda de variável CSS (canais RGB separados por espaço, em index.css),
 * aceitando a opacidade do Tailwind (ex.: bg-slate-950/40).
 * Tema claro e escuro (preferência da conta) só trocam as variáveis.
 */
const themed = (name) => `rgb(var(--${name}) / <alpha-value>)`;
const SLATE = Object.fromEntries(
  [50, 100, 200, 300, 400, 500, 600, 700, 800, 900, 950].map((step) => [step, themed(`slate-${step}`)]),
);

/** @type {import('tailwindcss').Config} */
export default {
  content: [
    "./index.html",
    "./src/**/*.{js,ts,jsx,tsx}",
  ],
  theme: {
    extend: {
      fontSize: {
        xs:   [px(12), { lineHeight: px(16) }],
        sm:   [px(13), { lineHeight: px(18) }],
        base: [px(14), { lineHeight: px(20) }],
        lg:   [px(16), { lineHeight: px(22) }],
        xl:   [px(18), { lineHeight: px(24) }],
        '2xl': [px(22), { lineHeight: px(28) }],
        '3xl': [px(28), { lineHeight: px(32) }],
        '4xl': [px(36), { lineHeight: px(40) }],
        '5xl': [px(48), { lineHeight: '1' }],
        '6xl': [px(60), { lineHeight: '1' }],
      },
      colors: {
        // Um único cinza: classes gray-* renderizam como slate-* (D-08).
        // Código novo usa slate-* diretamente. A escala vem de variáveis CSS
        // (index.css): o tema escuro inverte a escala, sem mudar as telas.
        slate: SLATE,
        gray: SLATE,

        background: themed('surface'),
        foreground: themed('slate-800'), // texto principal (14,6:1 no claro)
        border: themed('slate-200'),     // divisórias (decorativo)
        secondary: themed('slate-100'),  // superfícies neutras
        muted: {
          DEFAULT: themed('slate-100'),
          foreground: themed('slate-600'), // texto secundário (7,6:1 no branco, 6,9:1 no slate-100)
        },
        input: themed('input'),          // borda de campo (3,2:1 no branco; 3,6:1 no escuro)

        // Fundo de blocos de código e dicas: escuro nos dois temas.
        ink: {
          DEFAULT: '#0f172a',
          foreground: '#f1f5f9',
        },

        brand: {
          DEFAULT: '#168a42',           // verde Techub — logo, marca, anel de foco em fundo claro
          50:  themed('brand-50'),
          100: themed('brand-100'),
          200: themed('brand-200'),
          500: '#168a42',
          600: '#137a3a',               // verde de AÇÃO (branco 5,42:1)
          700: '#0f6b34',               // hover da ação / texto verde forte
          800: '#0c5a2c',
        },
        primary: {
          DEFAULT: '#137a3a',           // ação primária (D-07)
          hover: '#0f6b34',
          foreground: '#ffffff',
        },
        accent: {
          DEFAULT: '#1cca5b',           // decorativo apenas sobre fundo escuro; nunca como texto
          foreground: '#0f172a',
        },
        sidebar: {
          // Cor do menu (preferência da conta): verde mata por padrão; grafite, azul e petróleo
          // como alternativas — todas com texto branco ≥ 12:1 e o verde-sinal ≥ 6:1.
          DEFAULT: themed('sidebar'),
          border: 'rgba(255,255,255,0.10)',
          hover: 'rgba(255,255,255,0.10)',
          active: 'rgba(255,255,255,0.16)',
          signal: '#00D83A',            // ponto do logo; foco e item ativo sobre a mata (6,6:1)
        },

        // Tons semânticos — fg sobre bg ≥ 4,5:1 nos dois temas; solid com texto branco ≥ 4,5:1.
        success: {
          DEFAULT: '#137a3a',
          fg: themed('success-fg'),
          bg: themed('success-bg'),
          border: themed('success-border'),
          solid: '#137a3a',
        },
        warning: {
          DEFAULT: '#b45309',           // amber-700 (5,0:1 no branco)
          fg: themed('warning-fg'),
          bg: themed('warning-bg'),
          border: themed('warning-border'),
          solid: '#b45309',
        },
        danger: {
          DEFAULT: '#b91c1c',           // red-700 (6,5:1 no branco)
          fg: themed('danger-fg'),
          bg: themed('danger-bg'),
          border: themed('danger-border'),
          solid: '#b91c1c',
          hover: '#991b1b',
        },
        info: {
          DEFAULT: '#1d4ed8',           // blue-700 (6,7:1 no branco)
          fg: themed('info-fg'),
          bg: themed('info-bg'),
          border: themed('info-border'),
          solid: '#1d4ed8',
        },
        neutral: {
          DEFAULT: '#475569',
          fg: themed('neutral-fg'),
          bg: themed('neutral-bg'),
          border: themed('neutral-border'),
          solid: '#475569',
        },
      },
      // `bg-white` é a SUPERFÍCIE (cartões, painéis, campos): branca no tema claro e
      // escura no escuro. `text-white` continua branco (texto sobre botões e menu).
      backgroundColor: {
        white: themed('surface'),
      },
      // Cores usadas como TEXTO precisam clarear no tema escuro (a mesma cor como
      // FUNDO de botão continua a do claro, com texto branco).
      textColor: {
        primary: { DEFAULT: themed('primary-text') },
        brand: {
          600: themed('brand-600-text'),
          700: themed('brand-700-text'),
          800: themed('brand-800-text'),
        },
        success: { DEFAULT: themed('success-text') },
        warning: { DEFAULT: themed('warning-text') },
        danger: { DEFAULT: themed('danger-text') },
        info: { DEFAULT: themed('info-text') },
        neutral: { DEFAULT: themed('neutral-text') },
      },
      ringColor: {
        DEFAULT: '#168a42',
      },
      outlineColor: {
        ring: '#168a42',
        'ring-dark': '#00D83A',
      },
      zIndex: {
        sticky: '10',
        sidebar: '20',
        dropdown: '30',
        overlay: '40',
        modal: '1000',      // AppDrawer / AppModal / ConfirmDialog
        popover: '1100',    // menus e popovers portados acima de diálogos
        toast: '1200',
        tooltip: '1300',
      },
      maxWidth: {
        content: px(1600),  // telas de dados (UX-002)
        form: px(960),      // formulários e configurações
      },
      fontFamily: {
        sans: ['Inter', 'system-ui', 'sans-serif'],
        brand: ['Unbounded', 'Inter', 'sans-serif'], // só no logo (D-10)
      },
      borderRadius: {
        lg: '0.75rem',
        md: 'calc(0.75rem - 2px)',
        sm: 'calc(0.75rem - 4px)',
      },
      keyframes: {
        'slide-in-left': {
          from: { transform: 'translateX(-100%)' },
          to: { transform: 'translateX(0)' },
        },
      },
      animation: {
        'slide-in-left': 'slide-in-left 0.2s cubic-bezier(0.22, 0.61, 0.36, 1)',
      },
    },
  },
  plugins: [],
}
