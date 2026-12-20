import {Pipe, PipeTransform} from '@angular/core';
import {MetadataProvider} from "@mnema/_models/monitored-series/metadata";

@Pipe({
  name: 'metadataProvider',
})
export class MetadataProviderPipe implements PipeTransform {

  transform(value: MetadataProvider): string {
    switch (value) {
      case MetadataProvider.Hardcover:
        return "Hardcover";
      case MetadataProvider.Mangabaka:
        return "Mangabaka";
      case MetadataProvider.Upstream:
        return "Upstream";
    }
  }

}
