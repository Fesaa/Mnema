import {ChangeDetectionStrategy, Component, inject, model} from '@angular/core';
import {Notification} from "@mnema/_models/common/notifications";
import {NgbActiveModal} from "@ng-bootstrap/ng-bootstrap";
import {translate, TranslocoDirective} from "@jsverse/transloco";
import {SafeHtmlPipe} from "../../../_pipes/safe-html-pipe";
import {DatePipe} from "@angular/common";

@Component({
  selector: 'app-notification-info-modal',
  imports: [
    TranslocoDirective,
    SafeHtmlPipe,
    DatePipe
  ],
  templateUrl: './notification-info-modal.component.html',
  styleUrl: './notification-info-modal.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class NotificationInfoModalComponent {

  private readonly modal = inject(NgbActiveModal);

  notification = model.required<Notification>();

  close() {
    this.modal.close();
  }

  get body() {
    let raw = this.notification().body;
    return raw ? raw.replace(/\n/g, '<br>') : '';
  }

  protected readonly translate = translate;
}
