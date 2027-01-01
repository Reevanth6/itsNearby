import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_reach.dart';
import '../../../core/look/brand_colors.dart';
import '../../../core/look/fitting_row.dart';
import '../../../core/look/info_card.dart';
import '../../../core/look/labelled_field.dart';
import '../../../core/provider/evidence_api.dart';
import '../../../core/provider/evidence_chain.dart';
import '../../../core/provider/evidence_store.dart';
import '../../../core/provider/pick_cache.dart';
import '../../../core/provider/provider_api.dart';
import '../../../core/provider/provider_models.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../customer/profile/contact_layout.dart';
import '../today/today_providers.dart';
import 'evidence_picker.dart';
import 'evidence_type_choice.dart';
import 'evidence_uploads.dart';

/// API-40.19's limit of new files in one reply or appeal (`EvidenceRules.MaximumPerSubmission`,
/// DEC-066).
const claimFileLimit = 5;

/// API-40.19's GSTIN pattern; the API checks it again.
final _gstinPattern = RegExp(r'^[0-9]{2}[A-Z]{5}[0-9]{4}[A-Z][1-9A-Z]Z[0-9A-Z]$');

const _gstCertificateType = 'GST_CERTIFICATE';

/// SCR-MP-03's "Add more evidence" for a claim that [ProviderClaim.takesFiles], for a reply or an
/// appeal (ST-054 m3b, ST-093; UX SCR-MP-03 m3; PO AC-m3.2; design §9.8): what the file is, the
/// rights box, then the camera, the photos or the files, one upload at a time. [onReRead] reads
/// the claim again once a file joined it, or when the claim isn't what the screen shows; the
/// form's own line says which, beside its buttons. [onBusy] tells the reply or the appeal that a
/// file is on its way, until the read that shows it ends: one sent before would go without it.
class AddEvidence extends ConsumerStatefulWidget {
  const AddEvidence({
    super.key,
    required this.claim,
    required this.isRemoving,
    required this.onReRead,
    required this.onBusy,
  });

  final ProviderClaim claim;

  /// A file is being removed below: the last upload's line goes (A-UX8).
  final bool isRemoving;
  final Future<void> Function() onReRead;
  final ValueChanged<bool> onBusy;

  @override
  ConsumerState<AddEvidence> createState() => _AddEvidenceState();
}

class _AddEvidenceState extends ConsumerState<AddEvidence> {
  late final EvidenceUploads _uploads;
  final _gstin = TextEditingController();
  String? _pickedType;
  var _isAttested = false;
  var _hasTried = false;
  var _isReReading = false;

  /// How the last upload ended is said until another starts or a file is removed.
  var _isEndSaid = false;

  @override
  void didUpdateWidget(AddEvidence oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (widget.isRemoving && !oldWidget.isRemoving) _isEndSaid = false;
  }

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
    // An account change closes the claim screen (security S-23), and so this form: its dispose
    // stops the run on its way and deletes the kept copy (S-18).
  }

  @override
  void dispose() {
    // Gone mid-run (the claim moved on): the screen's busy flag is cleared after this frame, as a
    // parent can't be rebuilt while its tree is torn down (architect m3b review).
    if (_isOnItsWay) {
      final onBusy = widget.onBusy;
      WidgetsBinding.instance.addPostFrameCallback((_) => onBusy(false));
    }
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

  bool get _isOnItsWay => _uploads.isBusy || _isReReading;

  void _onUploadsChanged() {
    widget.onBusy(_isOnItsWay);
    setState(() => _isEndSaid = true);
  }

  Future<void> _reRead() async {
    _isReReading = true;
    widget.onBusy(true);
    await widget.onReRead();
    if (!mounted) return;
    _isReReading = false;
    widget.onBusy(_isOnItsWay);
  }

  /// A kind that the claim takes no more, once it is read again, is no choice (ST-120).
  String? get _evidenceType =>
      widget.claim.attachableTypes.contains(_pickedType) ? _pickedType : null;

  bool get _isPhoto => isPhotoKind(_evidenceType ?? '');

  String get _reference => _gstin.text.trim().toUpperCase();

  bool get _isGstinWrong =>
      _evidenceType == _gstCertificateType &&
      _reference.isNotEmpty &&
      !_gstinPattern.hasMatch(_reference);

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final isAppeal = widget.claim.status == 'REJECTED';
    final count = widget.claim.newFiles.length;
    final muted = TextStyle(color: BrandColors.of(context).mutedInk);
    return InfoCard(
      children: [
        Wrap(
          alignment: WrapAlignment.spaceBetween,
          crossAxisAlignment: WrapCrossAlignment.center,
          spacing: 12,
          children: [
            Semantics(
              header: true,
              child: Text(
                strings.mpClaimAddEvidence,
                style: Theme.of(context).textTheme.titleMedium,
              ),
            ),
            Text(strings.mpClaimNewFileCount(count), style: muted),
          ],
        ),
        if (count >= claimFileLimit)
          Text(isAppeal ? strings.mpClaimFileMaxAppeal : strings.mpClaimFileMaxReply)
        else ...[
          Text(isAppeal ? strings.mpClaimNeedAppeal : strings.mpClaimNeedReply),
          ..._form(strings),
        ],
        // Outside the form: the fifth file's "Added" is said although the form goes (A-UX8).
        if (_uploads.lastEnd case final end? when _isEndSaid)
          if (uploadEndText(strings, end) case final text when text.isNotEmpty)
            Semantics(container: true, liveRegion: true, child: Text(text)),
        if (_uploads.canRetry) _action(strings.mpClaimFileRetry, () => _follow(_uploads.retry())),
        if (_uploads.canRefresh)
          _action(strings.mpClaimFileRefresh, () => _follow(_uploads.refresh())),
      ],
    );
  }

  List<Widget> _form(AppLocalizations strings) => [
    EvidenceTypeChoice(
      types: widget.claim.attachableTypes,
      chosen: _evidenceType,
      errorText: _hasTried && _evidenceType == null ? strings.mpClaimFileTypeRequired : null,
      isEnabled: !_uploads.isBusy,
      onChosen: (type) => setState(() => _pickedType = type),
    ),
    if (_evidenceType != null) Text(_hint(strings)),
    if (_evidenceType == _gstCertificateType)
      LabelledField(
        label: strings.mpClaimGstin,
        child: TextField(
          controller: _gstin,
          enabled: !_uploads.isBusy,
          maxLength: 15,
          textCapitalization: TextCapitalization.characters,
          decoration: InputDecoration(
            helperText: strings.mpClaimGstinHint,
            errorText: _hasTried && _isGstinWrong ? strings.mpClaimGstinInvalid : null,
            errorMaxLines: 3,
          ),
          onChanged: (_) => setState(() {}),
        ),
      ),
    Text(strings.mpClaimNoAadhaar),
    Text(strings.mpClaimUploadPrivacy, style: Theme.of(context).textTheme.bodySmall),
    CheckboxListTile(
      value: _isAttested,
      onChanged: _uploads.isBusy ? null : (value) => setState(() => _isAttested = value!),
      title: Text(strings.mpClaimAttest),
      subtitle: _hasTried && !_isAttested ? Text(strings.mpClaimAttestRequired) : null,
      controlAffinity: ListTileControlAffinity.leading,
      contentPadding: EdgeInsets.zero,
    ),
    _sourceButtons(strings),
    _UploadProgress(uploads: _uploads, onCancel: _uploads.cancel),
  ];

  /// What the file must be; a work photo is asked for without other people or the home (ST-120).
  String _hint(AppLocalizations strings) => switch (_evidenceType) {
    workPhotoType => strings.mpClaimFileHintWorkPhoto,
    _ when _isPhoto => strings.mpClaimFileHintPhoto,
    _ => strings.mpClaimFileHintDocument,
  };

  /// A photo offers the camera first; a storefront's geotag is evidence (design §9.8 step 2).
  Widget _sourceButtons(AppLocalizations strings) {
    final sources = _isPhoto
        ? const [EvidenceSource.camera, EvidenceSource.photos]
        : const [EvidenceSource.files, EvidenceSource.camera];
    final style = contactButtonStyle(context);
    return FittingRow(
      style: style.textStyle!.resolve(const {}),
      items: [
        for (final (:source, :label, :icon) in [
          for (final source in sources)
            switch (source) {
              EvidenceSource.camera => (
                source: source,
                label: strings.mpClaimTakePhoto,
                icon: Icons.photo_camera_outlined,
              ),
              EvidenceSource.photos => (
                source: source,
                label: strings.mpClaimChoosePhoto,
                icon: Icons.image_outlined,
              ),
              EvidenceSource.files => (
                source: source,
                label: strings.mpClaimChooseFile,
                icon: Icons.description_outlined,
              ),
            },
        ])
          (
            words: label,
            // The icon, the gap after it and the button's sides.
            besides: 18 + 8 + 20,
            child: _sourceButton(label, icon, () => _pickFrom(source)),
          ),
      ],
    );
  }

  bool get _isOffline => ref.watch(apiReachProvider.select((reach) => reach.isOffline));

  Widget _sourceButton(String label, IconData icon, VoidCallback onPressed) => OutlinedButton.icon(
    style: contactButtonStyle(context),
    onPressed: _isOffline || _uploads.isBusy ? null : onPressed,
    icon: Icon(icon),
    label: Text(label),
  );

  Widget _action(String label, VoidCallback onPressed) => OutlinedButton(
    onPressed: _isOffline || _uploads.isBusy ? null : onPressed,
    child: Text(label),
  );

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
          _pickedType = null;
          _isAttested = false;
          _hasTried = false;
          _gstin.clear();
        });
        await _reRead();
      // S-7: a cancel or a lost answer may have come after the file joined the claim. Until the
      // read says so, an appeal or a reply would go without it.
      case UploadClaimChanged() || UploadCancelled() || UploadRefused(mediaId: String()):
        await _reRead();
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
