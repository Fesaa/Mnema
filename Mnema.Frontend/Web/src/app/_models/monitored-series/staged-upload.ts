export type StagedUpload = {
  id: string;
  files: StagedUploadFile[];
  books: StagedUploadBook[];
}

export type StagedUploadFile = {
  path: string;
  fileName: string;
  fileSize: number;
  volumeMarker: string;
  chapterMarker: string;
  matchedBookIndex: number | null;
}

export type StagedUploadBook = {
  volumeMarker: string;
  chapterMarker: string;
  title: string;
}
