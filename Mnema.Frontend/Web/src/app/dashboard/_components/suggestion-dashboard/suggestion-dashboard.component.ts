import {ChangeDetectionStrategy, Component, inject} from '@angular/core';
import {PageService} from "../../../_services/page.service";
import {RouterLink} from "@angular/router";
import {ToastService} from "../../../_services/toast.service";
import {TranslocoDirective} from "@jsverse/transloco";
import {ModalService} from "../../../_services/modal.service";
import {ManualContentAddModalComponent} from "../manual-content-add-modal/manual-content-add-modal.component";
import {DefaultModalOptions} from "@mnema/_models/common/default-modal-options";

@Component({
  selector: 'app-suggestion-dashboard',
  imports: [
    RouterLink,
    TranslocoDirective,
  ],
  templateUrl: './suggestion-dashboard.component.html',
  styleUrl: './suggestion-dashboard.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SuggestionDashboardComponent {

  private readonly pageService = inject(PageService);
  private readonly modalService = inject(ModalService);
  private readonly toastService = inject(ToastService);

  protected readonly pages = this.pageService.pages;

  protected manualAdd() {
    this.modalService.open(ManualContentAddModalComponent, DefaultModalOptions);
  }

  protected loadDefault() {
    this.pageService.loadDefault().subscribe({
      next: () => {
        this.pageService.refreshPages().subscribe();
      },
      error: (err) => {
        this.toastService.genericError(err.error.message);
      }
    })
  }

}
