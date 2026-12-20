import {Provider} from "@mnema/_models/downloads/page";


export type SearchInfo = {
  id: string;
  downloadUrl: string;
  name: string;
  description: string;
  size: string;
  tags: string[];
  imageUrl: string;
  releaseDate?: string;
  url: string;
  provider: Provider;
  monitoredSeriesId?: string;
}
