import 'package:file_selector/file_selector.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:image_picker/image_picker.dart';

/// Where a claim file comes from (design ST-054 §9.8): the camera, the photos, or the files.
enum EvidenceSource { camera, photos, files }

/// The document picker's choice: what API-60.1 takes for evidence. The bytes decide in the end.
const _evidenceFiles = XTypeGroup(
  label: 'PDF, JPG, PNG',
  extensions: ['pdf', 'jpg', 'jpeg', 'png'],
  mimeTypes: ['application/pdf', 'image/jpeg', 'image/png'],
);

/// The system pickers, which copy the pick into the app's cache and give its path; null when the
/// person picks nothing. No storage or media permission: each picker grants the one file. No
/// `imageQuality`, `maxWidth` or `maxHeight`: they re-encode the photo (architect m3b review).
class EvidencePicker {
  const EvidencePicker();

  Future<String?> pick(EvidenceSource source) async {
    final picked = switch (source) {
      EvidenceSource.camera => await ImagePicker().pickImage(source: ImageSource.camera),
      EvidenceSource.photos => await ImagePicker().pickImage(source: ImageSource.gallery),
      EvidenceSource.files => await openFile(acceptedTypeGroups: const [_evidenceFiles]),
    };
    return picked?.path;
  }
}

final evidencePickerProvider = Provider<EvidencePicker>((ref) => const EvidencePicker());
