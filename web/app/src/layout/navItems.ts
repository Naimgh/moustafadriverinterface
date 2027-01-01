import type { SvgIconComponent } from '@mui/icons-material';
import DashboardIcon from '@mui/icons-material/Dashboard';
import Inventory2Icon from '@mui/icons-material/Inventory2';
import ManageAccountsIcon from '@mui/icons-material/ManageAccounts';
import PointOfSaleIcon from '@mui/icons-material/PointOfSale';
import SearchIcon from '@mui/icons-material/Search';
import SettingsIcon from '@mui/icons-material/Settings';
import TwoWheelerIcon from '@mui/icons-material/TwoWheeler';
import UploadFileIcon from '@mui/icons-material/UploadFile';

/** The pages, in one place: side menu and phone bottom bar read from here (same as the Blazor app). */
export interface NavItem {
  title: string;
  shortTitle: string;
  path: string;
  icon: SvgIconComponent;
  inBottomBar: boolean;
  adminOnly: boolean;
}

export const navItems: NavItem[] = [
  { title: 'الرئيسية', shortTitle: 'الرئيسية', path: '/', icon: DashboardIcon, inBottomBar: true, adminOnly: false },
  { title: 'الطلبيات', shortTitle: 'الطلبيات', path: '/orders', icon: Inventory2Icon, inBottomBar: true, adminOnly: false },
  { title: 'بحث سريع', shortTitle: 'بحث', path: '/search', icon: SearchIcon, inBottomBar: true, adminOnly: false },
  { title: 'استيراد من PDF', shortTitle: 'استيراد', path: '/import', icon: UploadFileIcon, inBottomBar: false, adminOnly: false },
  { title: 'الدرايفرية', shortTitle: 'الدرايفرية', path: '/drivers', icon: TwoWheelerIcon, inBottomBar: true, adminOnly: true },
  { title: 'التسكير اليومي', shortTitle: 'التسكير', path: '/settlements', icon: PointOfSaleIcon, inBottomBar: true, adminOnly: false },
  { title: 'المستخدمين', shortTitle: 'المستخدمين', path: '/users', icon: ManageAccountsIcon, inBottomBar: false, adminOnly: true },
  { title: 'الإعدادات', shortTitle: 'الإعدادات', path: '/settings', icon: SettingsIcon, inBottomBar: false, adminOnly: true },
];

export function navFor(isAdmin: boolean): NavItem[] {
  return navItems.filter((item) => isAdmin || !item.adminOnly);
}

/** The menu item a path belongs to ("/" matches only itself). */
export function activeItem(pathname: string, items: NavItem[]): NavItem | undefined {
  return items.find((i) => (i.path === '/' ? pathname === '/' : pathname === i.path || pathname.startsWith(`${i.path}/`)));
}
