import {MonitoredChapter} from "@mnema/_models/monitored-series/monitored-series";

export interface VolumeGroup {
  key: string;
  volume: string;
  hasVolume: boolean;
  chapters: MonitoredChapter[];
  availableChapters: MonitoredChapter[];
  combineChapters: MonitoredChapter[];
  missingCount: number;
  upcomingCount: number;
  coverChapter: MonitoredChapter | null;
}
