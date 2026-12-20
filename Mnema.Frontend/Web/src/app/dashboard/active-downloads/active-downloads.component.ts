import {ChangeDetectionStrategy, Component, computed, inject, signal} from '@angular/core';
import {ContentStatePipe} from "../../_pipes/content-state.pipe";
import {ContentTitlePipe} from "../../_pipes/content-title.pipe";
import {ProviderNamePipe} from "../../_pipes/provider-name.pipe";
import {SpeedPipe} from "../../_pipes/speed.pipe";
import {SpeedTypePipe} from "../../_pipes/speed-type.pipe";
import {TimePipe} from "../../_pipes/time.pipe";
import {TranslocoDirective} from "@jsverse/transloco";
import {NgbTooltip} from "@ng-bootstrap/ng-bootstrap";
import {ContentState, InfoStat} from "@mnema/_models/downloads/stats";
import {ContentAction} from "@mnema/_models/downloads/content-action";
import {LoadingSpinnerComponent} from "../../shared/_component/loading-spinner/loading-spinner.component";
import {ModalService} from "../../_services/modal.service";
import {ContentService} from "../../_services/content.service";
import {ToastService} from "../../_services/toast.service";
import {ContentPickerDialogComponent} from "../_components/content-picker-dialog/content-picker-dialog.component";
import {
  DownloadFilesModalComponent
} from "../_components/download-files-modal/download-files-modal.component";
import {DefaultModalOptions} from "@mnema/_models/common/default-modal-options";
import {
  ManualContentAddModalComponent
} from "../_components/manual-content-add-modal/manual-content-add-modal.component";
import {StopRequest} from "@mnema/_models/downloads/search";
import {SuggestionDashboardComponent} from "../_components/suggestion-dashboard/suggestion-dashboard.component";
import {ActiveDownloadsService} from "./active-downloads.service";
import {
  DeleteDownloadModalComponent
} from "@mnema/dashboard/_components/delete-download-modal/delete-download-modal.component";
import {switchMap, tap} from "rxjs";

type DownloadGroupKey = 'waiting' | 'downloading' | 'cleanup' | 'queued' | 'ready';

type DownloadGroup = {
  key: DownloadGroupKey;
  items: InfoStat[];
};

const GROUP_ORDER: DownloadGroupKey[] = ['waiting', 'downloading', 'cleanup', 'queued', 'ready'];

@Component({
  selector: 'app-active-downloads',
  imports: [
    ContentStatePipe,
    ContentTitlePipe,
    ProviderNamePipe,
    SpeedPipe,
    SpeedTypePipe,
    TimePipe,
    TranslocoDirective,
    NgbTooltip,
    LoadingSpinnerComponent,
    SuggestionDashboardComponent,
  ],
  templateUrl: './active-downloads.component.html',
  styleUrl: './active-downloads.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ActiveDownloadsComponent {

  private readonly modalService = inject(ModalService);
  private readonly contentService = inject(ContentService);
  private readonly toastService = inject(ToastService);
  private readonly contentTitle = inject(ContentTitlePipe);
  private readonly service = inject(ActiveDownloadsService);

  protected readonly ContentState = ContentState;

  protected readonly loading = this.service.loading;
  protected readonly collapsedGroups = signal(new Set<DownloadGroupKey>());

  protected readonly groups = computed<DownloadGroup[]>(() => {
    const items = this.service.items();

    return GROUP_ORDER
      .map(key => ({
        key,
        items: items.filter(i => ActiveDownloadsComponent.groupOf(i.contentState) === key)
          .sort((a, b) => a.id.localeCompare(b.id)),
      }))
      .filter(g => g.items.length > 0);
  });

  private static groupOf(state: ContentState): DownloadGroupKey {
    switch (state) {
      case ContentState.Waiting:
        return 'waiting';
      case ContentState.Downloading:
      case ContentState.Loading:
        return 'downloading';
      case ContentState.Cleanup:
        return 'cleanup';
      case ContentState.Queued:
        return 'queued';
      default:
        return 'ready';
    }
  }

  private readonly actionConfigs: Partial<Record<ContentAction, {icon: string; tooltip: string; buttonClass: string}>> = {
    [ContentAction.Browse]: {icon: 'fa fa-folder', tooltip: 'table.actions.browse', buttonClass: 'btn-outline-primary'},
    [ContentAction.SetContent]: {icon: 'fa fa-list-check', tooltip: 'table.actions.set-content', buttonClass: 'btn-outline-primary'},
    [ContentAction.MarkReady]: {icon: 'fa fa-check', tooltip: 'table.actions.mark-ready', buttonClass: 'btn-outline-primary'},
    [ContentAction.EditMarkers]: {icon: 'fa fa-pencil', tooltip: 'table.actions.edit-markers', buttonClass: 'btn-outline-primary'},
    [ContentAction.Stop]: {icon: 'fa fa-trash', tooltip: 'table.actions.stop', buttonClass: 'btn-outline-danger'},
  };

  protected actionConfig(action: ContentAction) {
    return this.actionConfigs[action];
  }

  protected toggleGroup(key: DownloadGroupKey) {
    this.collapsedGroups.update(set => ActiveDownloadsComponent.toggled(set, key));
  }

  private static toggled<T>(set: Set<T>, value: T): Set<T> {
    const next = new Set(set);
    if (!next.delete(value)) {
      next.add(value);
    }
    return next;
  }

  async stop(info: InfoStat) {
    const [modal, component] = this.modalService.open(DeleteDownloadModalComponent, DefaultModalOptions);
    component.info.set(info);

    this.modalService.onClose$<boolean>(modal).pipe(
      switchMap(removeFromDownloadClient => {
        const req: StopRequest = {
          provider: info.provider,
          delete: true,
          id: info.id,
          deleteFromDownloadClient: removeFromDownloadClient,
        }

        return this.contentService.stop(req)
      }),
      tap(() => this.toastService.successLoco("downloads.active.toasts.stopped-success", {}, {title: this.contentTitle.transform(info.name)}))
    ).subscribe()
  }

  async browse(info: InfoStat) {
    await this.modalService.getDirectory(info.downloadDir, {showFiles: true});
  }

  markReady(info: InfoStat) {
    this.contentService.startDownload(info.provider, info.id).subscribe({
      next: () => {
        this.toastService.successLoco("downloads.active.toasts.mark-ready.success")
      },
      error: (err) => {
        this.toastService.genericError(err.error.message);
      }
    })
  }

  pickContent(info: InfoStat) {
    const [_, component] = this.modalService.open(ContentPickerDialogComponent, DefaultModalOptions);
    component.info.set(info);
  }

  editMarkers(info: InfoStat) {
    const [_, component] = this.modalService.open(DownloadFilesModalComponent, DefaultModalOptions);
    component.info.set(info);
  }

  runAction(action: ContentAction, info: InfoStat): void {
    switch (action) {
      case ContentAction.Browse:
        void this.browse(info);
        break;
      case ContentAction.SetContent:
        this.pickContent(info);
        break;
      case ContentAction.MarkReady:
        this.markReady(info);
        break;
      case ContentAction.EditMarkers:
        this.editMarkers(info);
        break;
      case ContentAction.Stop:
        void this.stop(info);
        break;
    }
  }

  manualAdd() {
    this.modalService.open(ManualContentAddModalComponent, DefaultModalOptions);
  }
}
