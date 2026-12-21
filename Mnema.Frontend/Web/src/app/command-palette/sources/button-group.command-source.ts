import {inject, Injectable} from '@angular/core';
import {Observable, of} from 'rxjs';
import {
  ButtonGroupService
} from '@mnema/_services/button-group.service';
import {CommandGroup, CommandItem} from '@mnema/_models/command-palette/command';
import {commandQueryTokens, scoreCommandText} from '../command-score';
import {CommandSource} from "@mnema/_models/command-palette/command";
import {Button, ButtonGroup, ButtonGroupKey} from "@mnema/_models/common/button-group";

const MAX_RESULTS_PER_GROUP = 8;

const DEFAULT_GROUP_KEYS = [ButtonGroupKey.Add, ButtonGroupKey.Search];

const GROUP_KEYS: Record<ButtonGroupKey, string> = {
  [ButtonGroupKey.Navigation]: 'navigation',
  [ButtonGroupKey.Search]: 'search',
  [ButtonGroupKey.Add]: 'add',
  [ButtonGroupKey.Settings]: 'settings',
};

@Injectable()
export class ButtonGroupCommandSource implements CommandSource {

  readonly key = 'button-groups';
  readonly minQueryLength = 1;
  readonly debounceMs = 0;
  readonly onlyWhenEmpty = false;

  private readonly buttonGroupService = inject(ButtonGroupService);

  search(query: string): Observable<CommandGroup[]> {
    return of(this.buildGroups(commandQueryTokens(query)));
  }

  defaultGroups(): CommandGroup[] {
    return this.buildGroups([], DEFAULT_GROUP_KEYS);
  }

  private buildGroups(tokens: string[], only?: ButtonGroupKey[]): CommandGroup[] {
    return this.buttonGroupService.allGroups()
      .map((group, index) => ({group, order: 10 + index * 10}))
      .filter(({group}) => !only || only.includes(group.key))
      .map(({group, order}) => this.toCommandGroup(group, order, tokens))
      .filter(group => group.items.length > 0);
  }

  private toCommandGroup(group: ButtonGroup, order: number, tokens: string[]): CommandGroup {
    const key = `button-group:${GROUP_KEYS[group.key]}`;

    return this.toGroup(key, group.title, order, tokens, group.buttons);
  }

  private toGroup(key: string, title: string, order: number, tokens: string[], buttons: Button[]): CommandGroup {
    const scored = buttons.map((button, index) => ({
      button,
      index,
      score: tokens.length === 0 ? 1 : scoreCommandText(tokens, button.title, title, ...(button.tags ?? [])),
    })).filter(entry => entry.score > 0);

    if (tokens.length > 0) {
      scored.sort((a, b) => b.score - a.score || a.index - b.index);
    }

    const visible = tokens.length === 0 ? scored : scored.slice(0, MAX_RESULTS_PER_GROUP);

    return {
      key,
      title,
      order,
      items: visible.map(({button, index}) => this.toItem(key, title, index, button)),
    };
  }

  private toItem(groupKey: string, groupTitle: string, index: number, button: Button): CommandItem {
    return {
      id: `${groupKey}:${index}`,
      title: button.title,
      subtitle: groupTitle,
      icon: button.icon,
      run: () => this.buttonGroupService.handleButtonClick(button),
    };
  }
}
