import React from 'react';

interface Props {
  text: string | null | undefined;
  className?: string;
  /** Maximum visible characters before truncating (hint only — CSS handles actual truncation) */
  maxChars?: number;
  /** If true, show full text in title on hover */
  withTitle?: boolean;
  /** Fallback text when empty */
  fallback?: string;
}

/**
 * Renders text with CSS ellipsis truncation and an optional title tooltip.
 * Always use inside a container with a defined width (or min-w-0 in flex/grid).
 */
export const TruncatedText: React.FC<Props> = ({
  text,
  className = '',
  withTitle = true,
  fallback = '—',
}) => {
  const display = text?.trim() || fallback;
  const hasContent = !!text?.trim();

  return (
    <span
      className={`block overflow-hidden text-ellipsis whitespace-nowrap ${className}`}
      title={withTitle && hasContent ? display : undefined}
    >
      {display}
    </span>
  );
};
