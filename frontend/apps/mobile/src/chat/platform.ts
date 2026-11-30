import * as Clipboard from "expo-clipboard";
import * as DocumentPicker from "expo-document-picker";

/** "Sao chép văn bản": the system clipboard. */
export async function copyText(text: string): Promise<void> {
  await Clipboard.setStringAsync(text);
}

/** The composer's attach button: the system file picker, returned as `File`s the upload hooks take. */
export async function pickFiles(): Promise<readonly File[]> {
  const result = await DocumentPicker.getDocumentAsync({
    multiple: true,
    copyToCacheDirectory: true,
  });
  if (result.canceled) return [];
  return Promise.all(
    result.assets.map(async (asset) => {
      const blob = await (await fetch(asset.uri)).blob();
      return new File([blob], asset.name, {
        type: asset.mimeType ?? "application/octet-stream",
      });
    }),
  );
}
