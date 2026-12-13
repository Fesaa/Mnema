import {ResolveFn} from '@angular/router';
import {ImportRun} from "@mnema/features/import-runs/models";
import {inject} from "@angular/core";
import {ImportRunService} from "@mnema/features/import-runs/import-run.service";

export const importRunResolver: ResolveFn<ImportRun> = (route, state) => {
  const importRunService = inject(ImportRunService);

  return importRunService.getById(route.paramMap.get('id')!);
};
