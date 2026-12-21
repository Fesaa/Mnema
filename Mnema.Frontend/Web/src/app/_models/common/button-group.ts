import {NavigationExtras} from "@angular/router";
import {Role} from "@mnema/_models/user/user";

export type ButtonPlacement = 'bar' | 'menu';

export interface Button {
  icon: string;
  title: string;
  navUrl?: string;
  navExtras?: NavigationExtras;
  onClick?: () => void;
  requiredRoles?: Role[];
  badge?: string;
  tags?: string[];
  placement?: Partial<Record<'desktop' | 'mobile', ButtonPlacement>>;
}

export enum ButtonGroupKey {
  Navigation = 0,
  Search = 1,
  Add = 2,
  Settings = 3,
}

export interface ButtonGroup {
  icon: string;
  title: string;
  key: ButtonGroupKey;
  buttons: Button[];
}
