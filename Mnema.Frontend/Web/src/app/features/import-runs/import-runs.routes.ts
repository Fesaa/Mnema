import {Routes} from "@angular/router";
import {ImportRunsListComponent} from "@mnema/features/import-runs/import-runs-list/import-runs-list.component";
import {
  ImportRunOverviewComponent
} from "@mnema/features/import-runs/import-run-overview/import-run-overview.component";
import {importRunResolver} from "@mnema/features/import-runs/import-run.resolver";


export const routes: Routes = [
  {
    path: '',
    component: ImportRunsListComponent,
  },
  {
    path: ':id',
    component: ImportRunOverviewComponent,
    resolve: {
      scan: importRunResolver
    }
  }
]
