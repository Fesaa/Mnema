import {InjectionToken} from '@angular/core';
import {CommandSource} from "@mnema/_models/command-palette/command";

export const COMMAND_SOURCES = new InjectionToken<CommandSource[]>('COMMAND_SOURCES');
