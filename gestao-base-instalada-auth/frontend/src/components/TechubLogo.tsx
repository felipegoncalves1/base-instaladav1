import React from 'react';

// ─── Types ────────────────────────────────────────────────────────────────────

interface TechubLogoProps {
  width?: number | string;
  height?: number | string;
  className?: string;
  showBackground?: boolean;
  /** Override font size. Default: '2rem'. Use '1.4rem' for sidebar. */
  fontSize?: string;
}

// ─── Single config — ajuste aqui e reflete em TODOS os locais ─────────────────
//
// Todos os valores em "em" são relativos ao fontSize → escalam automaticamente.
// Mude apenas este bloco para ajustar proporções globais do logo.
//
const CONFIG = {
  fontWeight: 300 as const,
  letterSpacing: '0.12em',
  markGap: '0.1em',           // espaço entre barra | ponto | barra
  markMarginLeft: '0.060em',  // gap entre "C" e o mark
  markMarginRight: '0.150em', // gap entre o mark e "U"
  barWidth: '0.105em',        // espessura das barras verticais brancas
  barHeight: '0.76em',        // altura das barras verticais brancas
  dotSize: '0.22em',          // tamanho do ponto verde
  horizontalPadding: '0.42em',
  verticalPadding: '0.22em',
};

// ─── Component ────────────────────────────────────────────────────────────────

const TechubLogo: React.FC<TechubLogoProps> = ({
  width,
  height,
  className,
  showBackground = true,
  fontSize = '2rem',
}) => (
  <div
    aria-label="TECHUB"
    role="img"
    className={className}
    style={{
      display: 'inline-flex',
      alignItems: 'center',
      justifyContent: 'center',
      width,
      height,
      maxWidth: '100%',
      whiteSpace: 'nowrap',
      overflow: 'visible',
      boxSizing: 'border-box',
      padding: showBackground
        ? `${CONFIG.verticalPadding} ${CONFIG.horizontalPadding}`
        : 0,
      background: showBackground ? '#000000' : 'transparent',
      color: '#FFFFFF',
      fontFamily: '"Unbounded", "Space Grotesk", "Futura", sans-serif',
      fontWeight: CONFIG.fontWeight,
      fontSize,
      lineHeight: 1,
      textTransform: 'uppercase',
      letterSpacing: CONFIG.letterSpacing,
      userSelect: 'none',
      flex: '0 0 auto',
    }}
  >
    {/* TEC */}
    <span style={{ display: 'inline-flex', alignItems: 'center' }}>
      TEC
    </span>

    {/* Separator: bar · dot · bar */}
    <span
      data-testid="techub-logo-mark"
      aria-hidden="true"
      style={{
        display: 'inline-flex',
        alignItems: 'center',
        gap: CONFIG.markGap,
        flexShrink: 0,
        marginLeft: CONFIG.markMarginLeft,
        marginRight: CONFIG.markMarginRight,
      }}
    >
      <span style={{ display: 'inline-block', width: CONFIG.barWidth, height: CONFIG.barHeight, background: '#FFFFFF', borderRadius: 999 }} />
      <span
        data-testid="techub-logo-dot"
        style={{ display: 'inline-block', width: CONFIG.dotSize, height: CONFIG.dotSize, background: '#00D83A', borderRadius: '50%' }}
      />
      <span style={{ display: 'inline-block', width: CONFIG.barWidth, height: CONFIG.barHeight, background: '#FFFFFF', borderRadius: 999 }} />
    </span>

    {/* UB */}
    <span style={{ display: 'inline-flex', alignItems: 'center' }}>
      UB
    </span>
  </div>
);

export default TechubLogo;
