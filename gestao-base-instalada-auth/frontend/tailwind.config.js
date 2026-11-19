/** @type {import('tailwindcss').Config} */
export default {
  content: [
    "./index.html",
    "./src/**/*.{js,ts,jsx,tsx}",
  ],
  theme: {
    extend: {
      colors: {
        background: '#ffffff',
        foreground: '#111827',
        border: '#e5e7eb',
        secondary: '#f3f4f6',
        primary: {
          DEFAULT: '#168a42', // Verde TECHUB
          foreground: '#ffffff',
        },
        accent: {
          DEFAULT: '#1cca5b',
          foreground: '#111827',
        },
        warning: '#e7b008',
        danger: '#ef4343',
        success: '#168a42',
        muted: {
          DEFAULT: '#f3f4f6',
          foreground: '#6b7280',
        }
      },
      fontFamily: {
        sans: ['Inter', 'system-ui', 'sans-serif'],
      },
      borderRadius: {
        lg: '0.75rem',
        md: 'calc(0.75rem - 2px)',
        sm: 'calc(0.75rem - 4px)',
      }
    },
  },
  plugins: [],
}
