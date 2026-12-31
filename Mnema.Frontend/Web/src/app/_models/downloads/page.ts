import {FormControlDefinition} from "@mnema/_models/generic-form/form";
import {MetadataBag} from "@mnema/_models/downloads/search";

export type Page = {
  id: string;
  sortValue: number;
  title: string;
  icon: string;
  provider: Provider;
  modifiers?: FormControlDefinition[];
  metadata?: FormControlDefinition[],
  customRootDir: string;
  defaultOptions: MetadataBag;
}

export enum Provider {
  Nyaa = 0,
  Mangadex = 1,
  Webtoons = 2,
  Dynasty = 3,
  Bato = 4,
  Weebdex = 5,
  Comix = 6,
  Kagane = 7,
  MadoKami = 8,
  AthreaScans = 9,
  GenericFile = 10,
  TopManhuaFan = 11,
  Manhwaus = 12,
  TappyToon = 13,
}

/** Mirror server list **/
export const TorrentProviders: Provider[] = [
  Provider.Nyaa,
]

export function isTorrentProvider(provider: Provider) {
  return TorrentProviders.includes(provider);
}

export const InUseProviders: Provider[] = [
  Provider.Nyaa,
  Provider.Mangadex,
  Provider.Webtoons,
  Provider.Dynasty,
  Provider.MadoKami,
  Provider.AthreaScans,
  Provider.TopManhuaFan,
  Provider.Manhwaus,
  Provider.TappyToon,
]
