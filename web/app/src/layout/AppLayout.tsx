import LogoutIcon from '@mui/icons-material/Logout';
import MenuIcon from '@mui/icons-material/Menu';
import {
  AppBar, BottomNavigation, BottomNavigationAction, Box, Drawer, IconButton, List, ListItemButton, ListItemIcon,
  ListItemText, Paper, Toolbar, Tooltip, Typography, useMediaQuery, useTheme,
} from '@mui/material';
import { useState } from 'react';
import { Outlet, useLocation, useNavigate } from 'react-router';
import type { Me } from '../api/types';
import { useAuth } from '../auth/AuthContext';
import { activeItem, navFor } from './navItems';

const drawerWidth = 240;

/** Top bar + side menu (desktop) or bottom bar and slide-out menu (phone). */
export function AppLayout({ me }: { me: Me }) {
  const theme = useTheme();
  const desktop = useMediaQuery(theme.breakpoints.up('md'));
  const { logout } = useAuth();
  const navigate = useNavigate();
  const { pathname } = useLocation();
  const [menuOpen, setMenuOpen] = useState(false);
  const items = navFor(me.isAdmin);
  const current = activeItem(pathname, items);
  const bottomItems = items.filter((i) => i.inBottomBar);

  const go = (path: string) => {
    setMenuOpen(false);
    navigate(path);
  };

  const menu = (
    <List component="nav" aria-label="القائمة" sx={{ pt: 1 }}>
      {items.map((item) => {
        const Icon = item.icon;
        return (
          <ListItemButton key={item.path} selected={current?.path === item.path} onClick={() => go(item.path)}>
            <ListItemIcon sx={{ minWidth: 40 }}>
              <Icon />
            </ListItemIcon>
            <ListItemText primary={item.title} />
          </ListItemButton>
        );
      })}
    </List>
  );

  return (
    <Box sx={{ display: 'flex', minHeight: '100vh' }}>
      <AppBar position="fixed" elevation={1} className="no-print" sx={{ zIndex: (t) => t.zIndex.drawer + 1 }}>
        <Toolbar variant="dense">
          {!desktop && (
            <IconButton color="inherit" edge="start" aria-label="القائمة" onClick={() => setMenuOpen(true)} sx={{ mr: 1 }}>
              <MenuIcon />
            </IconButton>
          )}
          <Typography variant="h6" component="div" noWrap sx={{ flexGrow: 1, fontWeight: 700 }}>
            {me.settings.companyName}
          </Typography>
          <Typography variant="body2" noWrap sx={{ display: { xs: "none", sm: "block" }, mr: 1 }}>
            {me.fullName || me.userName}
          </Typography>
          <Tooltip title="تسجيل خروج">
            <IconButton color="inherit" aria-label="تسجيل خروج" onClick={() => void logout()}>
              <LogoutIcon />
            </IconButton>
          </Tooltip>
        </Toolbar>
      </AppBar>

      {desktop ? (
        <Drawer
          className="no-print" variant="permanent" anchor="left"
          sx={{ width: drawerWidth, flexShrink: 0, '& .MuiDrawer-paper': { width: drawerWidth, boxSizing: 'border-box' } }}
        >
          <Toolbar variant="dense" />
          {menu}
        </Drawer>
      ) : (
        <Drawer anchor="left" open={menuOpen} onClose={() => setMenuOpen(false)}
          sx={{ '& .MuiDrawer-paper': { width: drawerWidth } }}>
          {menu}
        </Drawer>
      )}

      <Box component="main" sx={{ flexGrow: 1, p: { xs: 1.5, md: 3 }, pb: { xs: 10, md: 3 }, minWidth: 0 }}>
        <Toolbar variant="dense" className="no-print" />
        <Outlet />
      </Box>

      {!desktop && (
        <Paper elevation={3} className="no-print" sx={{ position: 'fixed', bottom: 0, left: 0, right: 0, zIndex: (t) => t.zIndex.appBar }}>
          <BottomNavigation showLabels value={current?.path ?? false} onChange={(_, path: string) => go(path)}>
            {bottomItems.map((item) => {
              const Icon = item.icon;
              return <BottomNavigationAction key={item.path} value={item.path} label={item.shortTitle} icon={<Icon />} sx={{ minWidth: 0, px: 0.5 }} />;
            })}
          </BottomNavigation>
        </Paper>
      )}
    </Box>
  );
}
