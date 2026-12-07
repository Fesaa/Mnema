import {ChangeDetectionStrategy, Component, computed, inject, TemplateRef} from '@angular/core';
import {Breakpoint, UtilityService} from "../_services/utility.service";
import {RouterLink, RouterLinkActive} from "@angular/router";
import {NavService} from "../_services/nav.service";
import {Button, ButtonGroupService} from "../_services/button-group.service";
import {TranslocoDirective} from "@jsverse/transloco";
import {NgTemplateOutlet} from "@angular/common";
import {NgbDropdown, NgbDropdownMenu, NgbDropdownToggle, NgbOffcanvas} from "@ng-bootstrap/ng-bootstrap";
import {PageService} from "../_services/page.service";
import {CommandPaletteService} from "../command-palette/command-palette.service";

@Component({
  selector: 'app-nav-header',
  templateUrl: './nav-header.component.html',
  styleUrl: './nav-header.component.scss',
  imports: [
    RouterLink,
    RouterLinkActive,
    TranslocoDirective,
    NgTemplateOutlet,
    NgbDropdown,
    NgbDropdownToggle,
    NgbDropdownMenu,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class NavHeaderComponent {

  private readonly navService = inject(NavService);
  private readonly utilityService = inject(UtilityService);
  private readonly pageService = inject(PageService);
  private readonly offcanvas = inject(NgbOffcanvas);
  private readonly commandPaletteService = inject(CommandPaletteService);
  protected readonly buttonGroupService = inject(ButtonGroupService);

  protected readonly showNav = this.navService.showNav;
  protected readonly isMobile = computed(() => this.utilityService.breakPoint() <= Breakpoint.Mobile);

  protected readonly primaryLinks = computed(() => [
    this.buttonGroupService.downloadsLink(),
    this.buttonGroupService.seriesLink(),
  ]);
  protected readonly notificationsLink = this.buttonGroupService.notificationsLink;
  protected readonly searchButtons = computed(() => this.buttonGroupService.searchGroup().buttons);
  protected readonly addButtons = computed(() => this.buttonGroupService.addGroup().buttons);
  protected readonly pageCount = computed(() => this.pageService.pages().length);

  protected openPalette() {
    this.offcanvas.dismiss();
    this.commandPaletteService.open();
  }

  protected openSheet(sheet: TemplateRef<unknown>) {
    this.offcanvas.open(sheet, {position: 'bottom', panelClass: 'nav-sheet'});
  }

  protected closeSheet() {
    this.offcanvas.dismiss();
  }

  protected run(button: Button) {
    this.offcanvas.dismiss();
    this.buttonGroupService.handleButtonClick(button);
  }
}
