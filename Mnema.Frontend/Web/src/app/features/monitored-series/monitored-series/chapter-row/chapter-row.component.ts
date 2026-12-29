import {ChangeDetectionStrategy, Component, computed, inject, input, output} from '@angular/core';
import {DecimalPipe, NgClass} from '@angular/common';
import {TranslocoDirective} from '@jsverse/transloco';
import {NgbDropdown, NgbDropdownItem, NgbDropdownMenu, NgbDropdownToggle, NgbTooltip} from '@ng-bootstrap/ng-bootstrap';
import {
  MonitoredChapterStatusPipe
} from '@mnema/features/monitored-series/pipes/monitored-chapter-status.pipe';
import {UtcToLocalTimePipe} from '@mnema/_pipes/utc-to-local.pipe';

import {ImageComponent} from "@mnema/shared/_component/image/image.component";
import {Format, MonitoredChapter, MonitoredChapterStatus, MonitoredSeries} from "@mnema/_models/monitored-series/monitored-series";
import {UtilityService} from "@mnema/_services/utility.service";
import {Breakpoint} from "@mnema/_models/common/breakpoint";

@Component({
  selector: 'app-chapter-row',
  imports: [
    ImageComponent, DecimalPipe, NgClass, TranslocoDirective, NgbDropdown, NgbDropdownItem, NgbDropdownMenu, NgbDropdownToggle, NgbTooltip, MonitoredChapterStatusPipe, UtcToLocalTimePipe],
  templateUrl: './chapter-row.component.html',
  styleUrl: './chapter-row.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true
})
export class ChapterRowComponent {
  private readonly utilityService = inject(UtilityService);

  protected readonly isMobile = computed(() => this.utilityService.breakPoint() <= Breakpoint.Mobile);

  readonly series = input.required<MonitoredSeries>();
  readonly chapter = input.required<MonitoredChapter>();
  readonly coverUrl = input<string | null>(null);
  readonly selectable = input(false);
  readonly selected = input(false);
  readonly coverUpdateInProgress = input(false);
  readonly buyInProgress = input(false);

  readonly selectedChange = output<MonitoredChapter>();
  readonly updateCover = output<MonitoredChapter>();
  readonly editFile = output<MonitoredChapter>();
  readonly setStatus = output<MonitoredChapter>();
  readonly buy = output<MonitoredChapter>();
  readonly coverError = output<string>();

  /** Only archives can be selected, don't waste the space on mobile */
  protected readonly showSelectCell = computed(() =>
    this.selectable() && (!this.isMobile() || this.series().format === Format.Archive));
  protected readonly canBuy = computed(() =>
    this.chapter().status === MonitoredChapterStatus.Locked && this.chapter().price != null);
  protected readonly canUpdateCover = computed(() =>
    this.series().format === Format.Archive
    && this.chapter().status === MonitoredChapterStatus.Available
    && !!this.chapter().filePath);
  protected readonly hasActions = computed(() =>
    this.canBuy() || !!this.chapter().refUrl || !!this.chapter().filePath);

  protected readonly Format = Format;
  protected readonly MonitoredChapterStatus = MonitoredChapterStatus;

  protected getStatusClass(status: MonitoredChapterStatus): string {
    switch (status) {
      case MonitoredChapterStatus.NotMonitored:
        return 'status-not-monitored';
      case MonitoredChapterStatus.Missing:
        return 'status-missing';
      case MonitoredChapterStatus.Upcoming:
        return 'status-upcoming';
      case MonitoredChapterStatus.Importing:
        return 'status-importing';
      case MonitoredChapterStatus.Available:
        return 'status-available';
      case MonitoredChapterStatus.Locked:
        return 'status-locked';
      default:
        return '';
    }
  }
}
