import createCache from '@emotion/cache';
import { createTheme } from '@mui/material/styles';
import { prefixer } from 'stylis';
import rtlPlugin from 'stylis-plugin-rtl';

/** Same colours and font as the Blazor app. */
export const theme = createTheme({
  direction: 'rtl',
  palette: {
    primary: { main: '#1565C0' },
    secondary: { main: '#00897B' },
    background: { default: '#f5f6f8' },
  },
  typography: {
    fontFamily: 'Cairo, Tahoma, "Segoe UI", sans-serif',
  },
  shape: { borderRadius: 10 },
});

/** Flips the CSS for right-to-left (Arabic). */
export const rtlCache = createCache({ key: 'muirtl', stylisPlugins: [prefixer, rtlPlugin] });
