import 'package:file_selector_platform_interface/file_selector_platform_interface.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:image_picker_platform_interface/image_picker_platform_interface.dart';
import 'package:itsnearby/features/provider/claim/evidence_picker.dart';

// The system pickers a claim file comes from (ST-054 m3b, design §9.8): what each is asked for.

class FakeImagePicker extends ImagePickerPlatform {
  final asked = <(ImageSource, ImagePickerOptions)>[];
  String? path = '/cache/7c9e6679-7425-40de-944b-e07fc1f90ae7123.jpg';

  @override
  Future<XFile?> getImageFromSource({
    required ImageSource source,
    ImagePickerOptions options = const ImagePickerOptions(),
  }) async {
    asked.add((source, options));
    return switch (path) {
      final String path => XFile(path),
      null => null,
    };
  }
}

class FakeFileSelector extends FileSelectorPlatform {
  final asked = <List<XTypeGroup>>[];

  @override
  Future<XFile?> openFile({
    List<XTypeGroup>? acceptedTypeGroups,
    String? initialDirectory,
    String? confirmButtonText,
  }) async {
    asked.add(acceptedTypeGroups ?? const []);
    return XFile('/cache/0f8fad5b-d9cb-469f-a165-70867728950e/bill.pdf');
  }
}

void main() {
  late FakeImagePicker images;
  late FakeFileSelector files;

  setUp(() {
    images = FakeImagePicker();
    files = FakeFileSelector();
    ImagePickerPlatform.instance = images;
    FileSelectorPlatform.instance = files;
  });

  const picker = EvidencePicker();

  test(
    'the camera and the photos are asked as they are, never re-encoded (architect m3b)',
    () async {
      expect(
        await picker.pick(EvidenceSource.camera),
        '/cache/7c9e6679-7425-40de-944b-e07fc1f90ae7123.jpg',
      );
      expect(await picker.pick(EvidenceSource.photos), isNotNull);

      expect(
        [for (final (source, _) in images.asked) source],
        [ImageSource.camera, ImageSource.gallery],
      );
      for (final (_, options) in images.asked) {
        expect((options.imageQuality, options.maxWidth, options.maxHeight), (null, null, null));
      }
    },
  );

  test('the files offer a PDF, JPG or PNG', () async {
    expect(
      await picker.pick(EvidenceSource.files),
      '/cache/0f8fad5b-d9cb-469f-a165-70867728950e/bill.pdf',
    );

    final group = files.asked.single.single;
    expect(group.extensions, ['pdf', 'jpg', 'jpeg', 'png']);
    expect(group.mimeTypes, ['application/pdf', 'image/jpeg', 'image/png']);
  });

  test('nothing picked is null', () async {
    images.path = null;

    expect(await picker.pick(EvidenceSource.camera), isNull);
  });
}
