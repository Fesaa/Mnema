import {Provider} from "@mnema/_models/downloads/page";
import {MetadataBag} from "@mnema/_models/downloads/search";

export interface ProviderSettings {
  provider: Provider;
  settings: MetadataBag;
  isEnabled: boolean;
}
