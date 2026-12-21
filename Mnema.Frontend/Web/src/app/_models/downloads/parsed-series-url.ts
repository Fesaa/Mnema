import {Provider} from '@mnema/_models/downloads/page';
import {MetadataProvider} from "@mnema/_models/monitored-series/metadata";

export interface ParsedSeriesUrl {
  provider: Provider | null;
  metadataProvider: MetadataProvider | null;
  externalId: string;
  seriesName: string;
  description: string | null;
  coverUrl: string | null;
}
