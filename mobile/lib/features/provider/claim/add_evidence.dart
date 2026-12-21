import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_reach.dart';
import '../../../core/provider/evidence_api.dart';
import '../../../core/provider/evidence_chain.dart';
import '../../../core/provider/evidence_store.dart';
import '../../../core/provider/pick_cache.dart';
import '../../../core/provider/provider_api.dart';
import '../../../core/provider/provider_models.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../today/today_providers.dart';
import 'claim_text.dart';
import 'evidence_picker.dart';
import 'evidence_uploads.dart';

/// API-40.19's limit of files on one claim (`EvidenceRules.MaximumPerClaim`).
const claimFileLimit = 5;

/// API-40.19's GSTIN pattern; the API checks it again.
final _gstinPattern = RegExp(r'^[0-9]{2}[A-Z]{5}[0-9]{4}[A-Z][1-9A-Z]Z[0-9A-Z]$');

const _gstCertificateType = 'GST_CERTIFICATE';

/// SCR-MP-03's "Add more evidence" for an INFO_REQUESTED claim (ST-054 m3b; UX SCR-MP-03 m3; PO
/// AC-m3.2; design §9.8): what the file is, the rights box, then the camera, the photos or the
/// files, one upload at a time. [onReRead] reads the claim again once a file joined it, or when
/// the claim isn't what the screen shows; the form's own line says which, beside its buttons.
/// [onBusy] tells the reply whether a file is on its way.
class AddEvidence extends ConsumerStatefulWidget {
  const AddEvidence({super.key, required this.claim, required this.onReRead, required this.onBusy});

  final ProviderClaim claim;
  final VoidCallback onReRead;
  final ValueChanged<bool> onBusy;

  @override
  ConsumerState<AddEvidence> createState() => _AddEvidenceState();
}

class _AddEvidenceState extends ConsumerState<AddEvidence> {
  late final EvidenceUploads _uploads;
  late final ProviderSubscription<String?> _account;
  final _gstin = TextEditingController();
  String? _evidenceType;
  var _isAttested = false;
  var _hasTried = false;

  @override
  void initState() {
    super.initState();
    // The container, not this state's ref: a run that outlives the screen still asks it who is
    // signed in, after its cancel has been checked.
    final container = ProviderScope.containerOf(context, listen: false);
    // The form's account, once: a Try again after a switch runs as it, and the guard stops it.
    final userId = container.read(providerAccountProvider) ?? '';
    _uploads = EvidenceUploads(
      makeChain: _chainMaker(container, userId),
      pickCache: container.read(pickCacheProvider),
    )..addListener(_onUploadsChanged);
    _account = container.listen(providerAccountProvider, (_, _) => _uploads.leaveAccount());
  }

  @override
  void dispose() {
    // Gone mid-run (the claim moved on): the screen's busy flag is cleared after this frame, as a
    // parent can't be rebuilt while its tree is torn down (architect m3b review).
    if (_uploads.isBusy) {
      final onBusy = widget.onBusy;
      WidgetsBinding.instance.addPostFrameCallback((_) => onBusy(false));
    }
    _account.close();
    _uploads
      ..removeListener(_onUploadsChanged)
      ..dispose();
    _gstin.dispose();
    super.dispose();
  }

  ChainMaker _chainMaker(ProviderContainer container, String userId) =>
      (cancelToken, onStage) => EvidenceChain(
        api: container.read(evidenceApiProvider),
        store: container.read(evidenceStoreProvider),
        pickCache: container.read(pickCacheProvider),
        userId: userId,
        signedInUserId: () => container.read(providerAccountProvider),
        newKey: container.read(providerApiProvider).newIdempotencyKey,
        cancelToken: cancelToken,
        onStage: onStage,
      );

  void _onUploadsChanged() {
    widget.onBusy(_uploads.isBusy);
    setState(() {});
  }

  bool get _isPhoto => _evidenceType == storefrontPhotoType;

  String get _reference => _gstin.text.trim().toUpperCase();

  bool get _isGstinWrong =>
      _evidenceType == _gstCertificateType &&
      _reference.isNotEmpty &&
      !_gstinPattern.hasMatch(_reference);

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final isFull = widget.claim.evidence.length >= claimFileLimit;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text(strings.mpClaimAddEvidence, style: Theme.of(context).textTheme.titleMedium),
        Text(strings.mpClaimFileCount(widget.claim.evidence.length)),
        if (isFull) Text(strings.mpClaimFileMax) else ..._form(strings),
      ],
    );
  }

  List<Widget> _form(AppLocalizations strings) => [
    _TypeChoice(
      types: widget.claim.attachableTypes,
      chosen: _evidenceType,
      errorText: _hasTried && _evidenceType == null ? strings.mpClaimFileTypeRequired : null,
      isEnabled: !_uploads.isBusy,
      onChosen: (type) => setState(() => _evidenceType = type),
    ),
    if (_evidenceType != null)
      Text(_isPhoto ? strings.mpClaimFileHintPhoto : strings.mpClaimFileHintDocument),
    if (_evidenceType == _gstCertificateType)
      TextField(
        controller: _gstin,
        enabled: !_uploads.isBusy,
        maxLength: 15,
        textCapitalization: TextCapitalization.characters,
        decoration: InputDecoration(
          labelText: strings.mpClaimGstin,
          helperText: strings.mpClaimGstinHint,
          errorText: _hasTried && _isGstinWrong ? strings.mpClaimGstinInvalid : null,
        ),
        onChanged: (_) => setState(() {}),
      ),
    const SizedBox(height: 8),
    Text(strings.mpClaimUploadPrivacy),
    CheckboxListTile(
      value: _isAttested,
      onChanged: _uploads.isBusy ? null : (value) => setState(() => _isAttested = value!),
      title: Text(strings.mpClaimAttest),
      subtitle: _hasTried && !_isAttested ? Text(strings.mpClaimAttestRequired) : null,
      controlAffinity: ListTileControlAffinity.leading,
      contentPadding: EdgeInsets.zero,
    ),
    ..._sourceButtons(strings),
    _UploadProgress(uploads: _uploads, onCancel: _uploads.cancel),
    Semantics(
      container: true,
      liveRegion: true,
      child: Text(switch (_uploads.lastEnd) {
        final UploadEnd end => uploadEndText(strings, end),
        null => '',
      }),
    ),
    if (_uploads.canRetry) _action(strings.mpClaimFileRetry, () => _follow(_uploads.retry())),
    if (_uploads.canRefresh) _action(strings.mpClaimFileRefresh, () => _follow(_uploads.refresh())),
  ];

  /// A storefront photo offers the camera first: its geotag is evidence (design §9.8 step 2).
  List<Widget> _sourceButtons(AppLocalizations strings) {
    final sources = _isPhoto
        ? const [EvidenceSource.camera, EvidenceSource.photos]
        : const [EvidenceSource.files, EvidenceSource.camera];
    return [
      for (final source in sources)
        _action(switch (source) {
          EvidenceSource.camera => strings.mpClaimTakePhoto,
          EvidenceSource.photos => strings.mpClaimChoosePhoto,
          EvidenceSource.files => strings.mpClaimChooseFile,
        }, () => _pickFrom(source)),
    ];
  }

  Widget _action(String label, VoidCallback onPressed) {
    final isOffline = ref.watch(apiReachProvider.select((reach) => reach.isOffline));
    return OutlinedButton(
      style: OutlinedButton.styleFrom(minimumSize: const Size.fromHeight(48)),
      onPressed: isOffline || _uploads.isBusy ? null : onPressed,
      child: Text(label),
    );
  }

  Future<void> _pickFrom(EvidenceSource source) async {
    setState(() => _hasTried = true);
    final evidenceType = _evidenceType;
    if (evidenceType == null || !_isAttested || _isGstinWrong) return;
    final path = await ref.read(evidencePickerProvider).pick(source);
    if (path == null || !mounted) return;
    final reference = evidenceType == _gstCertificateType && _reference.isNotEmpty
        ? _reference
        : null;
    await _follow(
      _uploads.start(
        EvidenceUpload(
          claimId: widget.claim.id,
          businessId: widget.claim.businessId,
          evidenceType: evidenceType,
          path: path,
          ticketKey: ref.read(providerApiProvider).newIdempotencyKey(),
          reference: reference,
        ),
      ),
    );
  }

  Future<void> _follow(Future<UploadEnd> run) async {
    final end = await run;
    if (!mounted) return;
    switch (end) {
      case UploadAdded():
        setState(() {
          _evidenceType = null;
          _isAttested = false;
          _hasTried = false;
          _gstin.clear();
        });
        widget.onReRead();
      case UploadClaimChanged():
        widget.onReRead();
      default:
        break;
    }
  }
}

/// What an ended upload says (ST-053 §28.5; UX SCR-MP-03 m3). A sign-out says nothing: the screen
/// is replaced.
String uploadEndText(AppLocalizations strings, UploadEnd end) => switch (end) {
  UploadAdded() => strings.mpClaimFileAdded,
  UploadStillChecking() => strings.mpClaimFileStillChecking,
  UploadCancelled() => strings.mpClaimFileCancelled,
  UploadClaimChanged() => strings.mpClaimChanged,
  UploadSignedOut() => '',
  UploadRefused(:final problem) => switch (problem) {
    UploadProblem.tooBig => strings.mpClaimFileTooBig,
    UploadProblem.wrongType => strings.mpClaimFileType,
    UploadProblem.wrongTypePhoto => strings.mpClaimFileTypePhoto,
    UploadProblem.dailyLimit => strings.mpClaimFileDailyLimit,
    UploadProblem.blocked => strings.mpClaimFileBlocked,
    UploadProblem.connectionLost => strings.mpClaimFileConnectionLost,
    UploadProblem.failed => strings.mpClaimFileFailed,
  },
};

/// What the file is: the document types, then the photo (UX U33).
class _TypeChoice extends StatelessWidget {
  const _TypeChoice({
    required this.types,
    required this.chosen,
    required this.errorText,
    required this.isEnabled,
    required this.onChosen,
  });

  final List<String> types;
  final String? chosen;
  final String? errorText;
  final bool isEnabled;
  final ValueChanged<String> onChosen;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return RadioGroup<String>(
      groupValue: chosen,
      // A radio only ever chooses its value; none can be cleared.
      onChanged: (type) => onChosen(type!),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Text(strings.mpClaimFileTypeLegend),
          for (final type in types)
            RadioListTile<String>(
              value: type,
              enabled: isEnabled,
              title: Text(evidenceTypeText(strings, type)),
              contentPadding: EdgeInsets.zero,
            ),
          if (errorText case final String text)
            Text(text, style: TextStyle(color: Theme.of(context).colorScheme.error)),
        ],
      ),
    );
  }
}

/// The run on its way: "Preparing…", "Uploading 40%", "Checking the file…", with Cancel.
class _UploadProgress extends StatelessWidget {
  const _UploadProgress({required this.uploads, required this.onCancel});

  final EvidenceUploads uploads;
  final VoidCallback onCancel;

  @override
  Widget build(BuildContext context) {
    final stage = uploads.stage;
    if (stage == null) return const SizedBox.shrink();
    final strings = AppLocalizations.of(context);
    final isUploading = stage == UploadStage.uploading;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        LinearProgressIndicator(value: isUploading ? uploads.percent / 100 : null),
        Text(switch (stage) {
          UploadStage.preparing => strings.mpClaimPreparing,
          UploadStage.uploading => strings.mpClaimUploading(uploads.percent),
          UploadStage.checking => strings.mpClaimChecking,
        }),
        TextButton(
          style: TextButton.styleFrom(minimumSize: const Size.fromHeight(48)),
          onPressed: onCancel,
          child: Text(strings.mpClaimFileCancel),
        ),
      ],
    );
  }
}
