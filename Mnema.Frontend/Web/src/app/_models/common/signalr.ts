import {ContentState, SpeedType} from "@mnema/_models/downloads/stats";
import {Provider} from "@mnema/_models/downloads/page";

export type ContentSizeUpdate = {
  contentId: string;
  size: string;
};

export type ContentProgressUpdate = {
  contentId: string;
  progress: number;
  estimated?: number;
  speed_type: SpeedType;
  speed: number;
};

export type AddContent = {
  provider: Provider;
  contentId: string;
  contentState: ContentState;
  name: string;
  ref_url: string;
  size: string;
  downloading: boolean;
  progress: number;
  estimated?: number;
  speed_type: SpeedType;
  speed: number;
  download_dir: string;
};

export type DeleteContent = {
  contentId: string;
};

export type ContentStateUpdate = {
  contentId: string;
  contentState: ContentState;
};

export enum EventType {
  ContentInfoUpdate = "ContentInfoUpdate",
  ContentSizeUpdate = "ContentSizeUpdate",
  ContentProgressUpdate = "ContentProgressUpdate",
  ContentStateUpdate = "ContentStateUpdate",
  AddContent = "AddContent",
  DeleteContent = "DeleteContent",
  Notification = "Notification",
  NotificationRead = "NotificationRead",
  NotificationAdd = "NotificationAdd",
  BulkContentInfoUpdate = "BulkContentInfoUpdate",
  MetadataRefreshed= "MetadataRefreshed",
  RefreshDashboard = "RefreshDashboard",
  ScanUpdated = "ScanUpdated",
  ActivityUpdated = "ActivityUpdated",
}

export interface Event<T> {
  type: EventType;
  data: T;
}
