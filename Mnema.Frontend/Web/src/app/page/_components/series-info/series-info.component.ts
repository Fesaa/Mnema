import {ChangeDetectionStrategy, Component, computed, inject, model} from '@angular/core';
import {NgbActiveModal} from "@ng-bootstrap/ng-bootstrap";
import {Series} from "@mnema/_models/monitored-series/series";
import {translate, TranslocoDirective} from "@jsverse/transloco";
import {UtcToLocalTimePipe} from "../../../_pipes/utc-to-local.pipe";
import {PersonRolePipe} from "@mnema/_pipes/person-role.pipe";

import {CoverDirective} from "@mnema/_directives/cover.directive";
@Component({
  selector: 'app-series-info',
  imports: [
    CoverDirective,
    TranslocoDirective,
    UtcToLocalTimePipe,
    PersonRolePipe
  ],
  templateUrl: './series-info.component.html',
  styleUrl: './series-info.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SeriesInfoComponent {

  private readonly modal = inject(NgbActiveModal);
  series = model.required<Series |null>();

  protected seriesTitle = computed(() => this.series()?.title ?? translate('components.shared.unknown'));
  protected coverUrl = computed(() => {
    return this.series()?.coverUrl || null;
  });

  close() {
    this.modal.dismiss();
  }



}
