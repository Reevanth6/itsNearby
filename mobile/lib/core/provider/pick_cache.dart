import 'dart:io';
import 'dart:typed_data';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:path_provider/path_provider.dart';

import '../error_reporting.dart';

/// A UUID as the pickers name their copies (`java.util.UUID`'s text): 8-4-4-4-12 hex digits.
const _uuid = r'[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}';

/// The directory a picker copies a file or a gallery photo into: `{cacheDir}/{uuid}/{name}`.
final _pickDirectoryName = RegExp('^$_uuid\$');

/// A camera photo: `File.createTempFile(uuid, ".jpg")` adds digits between the two. PNG and JPEG
/// for the gallery's copies image_picker may make without a directory.
final _pickFileName = RegExp('^$_uuid[0-9]*\\.(jpg|jpeg|png)\$', caseSensitive: false);

/// The copies the pickers leave in the app's cache (design ST-054 §9.8, security S-9 "local
/// copies"): the chain deletes its own when it ends; [sweep] deletes any left by a process that
/// was killed, at sign-out, an account switch and app start. Only what the pickers name goes;
/// anything else in the cache stays (architect m3b review).
class PickCache {
  PickCache(this._cacheDirectory);

  final Future<Directory> Function() _cacheDirectory;

  /// A pick's bytes, read once for the chain; null when it holds more than [maxBytes], which is
  /// then never read into memory.
  Future<Uint8List?> read(String path, {required int maxBytes}) async {
    final file = File(path);
    if (await file.length() > maxBytes) return null;
    return file.readAsBytes();
  }

  /// Deletes one pick's copy and, for `{uuid}/{name}`, its directory; a path that isn't a pick's
  /// copy in the cache is left alone. Never throws: a copy that can't be deleted is reported and
  /// left to the next sweep.
  Future<void> forget(String path) async {
    try {
      final cache = (await _cacheDirectory()).absolute.path;
      final file = File(path).absolute;
      final parent = file.parent;
      if (parent.path == cache && _pickFileName.hasMatch(_nameOf(file))) {
        if (await file.exists()) await file.delete();
      } else if (parent.parent.path == cache && _pickDirectoryName.hasMatch(_nameOf(parent))) {
        if (await parent.exists()) await parent.delete(recursive: true);
      }
    } on Exception catch (error, stack) {
      _reportWithoutPath(error, stack, 'while deleting a picked file');
    }
  }

  /// Deletes every pick's copy in the cache. Never throws.
  Future<void> sweep() async {
    try {
      final cache = await _cacheDirectory();
      if (!await cache.exists()) return;
      await for (final entry in cache.list(followLinks: false)) {
        final name = _nameOf(entry);
        // Not followed: a link with a pick's name goes itself, never what it points to.
        final isPick = entry is Directory
            ? _pickDirectoryName.hasMatch(name)
            : _pickFileName.hasMatch(name);
        if (isPick) await entry.delete(recursive: true);
      }
    } on Exception catch (error, stack) {
      // A refused or missing cache: nothing of the session's is readable there either.
      _reportWithoutPath(error, stack, 'while sweeping picked files');
    }
  }

  /// A file error's path holds the picked document's own name (security S-19, ARC-09.1): only
  /// its message and the system's error are reported.
  static void _reportWithoutPath(Exception error, StackTrace stack, String context) => reportError(
    error is FileSystemException ? FileSystemException(error.message, '', error.osError) : error,
    stack,
    context,
  );

  static String _nameOf(FileSystemEntity entry) =>
      entry.uri.pathSegments.lastWhere((segment) => segment.isNotEmpty, orElse: () => '');
}

/// The app's cache, where both pickers copy what is picked (`Context.getCacheDir()`).
final pickCacheProvider = Provider<PickCache>((ref) => PickCache(getTemporaryDirectory));
