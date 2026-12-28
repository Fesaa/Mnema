import {ChangeDetectionStrategy, Component, computed, inject, TemplateRef} from '@angular/core';
import {UtilityService} from "../_services/utility.service";
import {RouterLink, RouterLinkActive} from "@angular/router";
import {NavService} from "../_services/nav.service";
import {ButtonGroupService} from "../_services/button-group.service";
import {TranslocoDirective} from "@jsverse/transloco";
import {NgTemplateOutlet} from "@angular/common";
import {NgbDropdown, NgbDropdownMenu, NgbDropdownToggle, NgbOffcanvas, NgbTooltip} from "@ng-bootstrap/ng-bootstrap";
import {PageService} from "../_services/page.service";
import {CommandPaletteService} from "../command-palette/command-palette.service";
import {Breakpoint} from "@mnema/_models/common/breakpoint";
import {Button} from "@mnema/_models/common/button-group";
import {ActivityService} from "../_services/activity.service";
import {ActivityPanelComponent} from "./activity-panel/activity-panel.component";
import {VersionService} from "@mnema/_services/version.service";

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
    ActivityPanelComponent,
    NgbTooltip,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class NavHeaderComponent {

  private readonly navService = inject(NavService);
  private readonly utilityService = inject(UtilityService);
  private readonly pageService = inject(PageService);
  private readonly offcanvas = inject(NgbOffcanvas);
  private readonly activityService = inject(ActivityService);
  protected readonly commandPaletteService = inject(CommandPaletteService);
  protected readonly buttonGroupService = inject(ButtonGroupService);
  protected readonly versionService = inject(VersionService);

  protected readonly showNav = this.navService.showNav;
  protected readonly isMobile = computed(() => this.utilityService.breakPoint() <= Breakpoint.Mobile);

  private readonly surface = computed(() => this.isMobile() ? 'mobile' : 'desktop');
  private readonly placementOf = (button: Button) => button.placement?.[this.surface()] ?? 'menu';

  /** Always visible, in the top bar or the tab bar */
  protected readonly barLinks = computed(() => this.buttonGroupService.allGroups()
    .flatMap(group => group.buttons)
    .filter(button => this.placementOf(button) === 'bar'));
  protected readonly notificationsLink = this.buttonGroupService.notificationsLink;
  protected readonly runningActivities = computed(() => this.activityService.running().length);
  protected readonly hasUnseenFailure = this.activityService.hasUnseenFailure;
  protected readonly searchButtons = computed(() => this.buttonGroupService.searchGroup().buttons
    .filter(button => this.placementOf(button) === 'menu'));
  protected readonly addButtons = computed(() => this.buttonGroupService.addGroup().buttons
    .filter(button => this.placementOf(button) === 'menu'));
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
