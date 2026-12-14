import {ChangeDetectionStrategy, Component, computed, EventEmitter, inject, signal} from '@angular/core';
import {translate, TranslocoDirective} from "@jsverse/transloco";
import {PageLoader, PaginatorComponent} from "@mnema/shared/_component/paginator/paginator.component";
import {ReleasesService} from "@mnema/dashboard/release-history/releases.service";
import {ContentReleaseDto} from "@mnema/dashboard/release-history/release";
import {DatePipe} from "@angular/common";
import {DefaultValuePipe} from "@mnema/_pipes/default-value.pipe";
import {ModalService} from "@mnema/_services/modal.service";
import {debounce, form, FormField} from "@angular/forms/signals";
import {NgbTooltip} from "@ng-bootstrap/ng-bootstrap";
import {ProviderNamePipe} from "@mnema/_pipes/provider-name.pipe";
import {BadgeComponent} from "@mnema/shared/_component/badge/badge.component";

type ReleaseDay = {
  day: string;
  releases: ContentReleaseDto[];
};

@Component({
  selector: 'app-release-history',
  imports: [
    TranslocoDirective,
    PaginatorComponent,
    DatePipe,
    DefaultValuePipe,
    FormField,
    NgbTooltip,
    ProviderNamePipe,
    BadgeComponent,
  ],
  templateUrl: './release-history.component.html',
  styleUrl: './release-history.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ReleaseHistoryComponent {

  private readonly releasesService = inject(ReleasesService);
  private readonly modalService = inject(ModalService);

  protected readonly imported = signal(false);
  private readonly query = signal('');
  protected readonly queryForm = form(this.query, schemaPath => {
    debounce(schemaPath, 200);
  });

  protected pageReloader = new EventEmitter<void>();
  protected readonly pageLoader = computed<PageLoader<ContentReleaseDto>>(() => {
    const imported = this.imported();
    const query = this.query();

    return (pageNumber: number, pageSize: number) => {
      return imported
        ? this.releasesService.getImportedReleases(pageNumber, pageSize, query)
        : this.releasesService.getGrabbedReleases(pageNumber, pageSize, query);
    }
  });

  protected groupByDay(releases: ContentReleaseDto[]): ReleaseDay[] {
    const days: ReleaseDay[] = [];

    for (const release of releases) {
      const day = release.releaseDate.substring(0, 10);
      const current = days[days.length - 1];

      if (current?.day === day) {
        current.releases.push(release);
      } else {
        days.push({day, releases: [release]});
      }
    }

    return days;
  }

  protected dayLabel(day: string): string | null {
    const today = new Date();
    const yesterday = new Date();
    yesterday.setDate(today.getDate() - 1);

    if (day === ReleaseHistoryComponent.isoDay(today)) return translate('downloads.page.history.today-label');
    if (day === ReleaseHistoryComponent.isoDay(yesterday)) return translate('downloads.page.history.yesterday-label');
    return null;
  }

  protected trackBy(_: number, release: ContentReleaseDto) {
    return release.id;
  }

  protected setImported(imported: boolean) {
    this.imported.set(imported);
  }

  protected async delete(release: ContentReleaseDto) {
    if (!await this.modalService.confirm({
      question: translate('downloads.page.history.confirm-delete', {id: release.releaseId})
    })) return;

    this.releasesService.deleteRelease(release.id).subscribe(() => this.pageReloader.emit());
  }

  private static isoDay(date: Date): string {
    const month = String(date.getMonth() + 1).padStart(2, '0');
    const day = String(date.getDate()).padStart(2, '0');
    return `${date.getFullYear()}-${month}-${day}`;
  }
}
