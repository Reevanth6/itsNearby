import 'public_branch.dart';

// Whose page it is (DEC-084, BUG-053): the web's `shopTitleOf` and the API's `BranchNames`, so a
// shop's screen, its page and its search card agree.

/// As the API joins the two on a search card (`BranchNames.CardJoiner`).
const _joiner = ' – ';
final _word = RegExp(r'[\p{L}\p{M}\p{N}]+', unicode: true);

/// ZWJ, ZWNJ and other format characters, which no one sees.
final _format = RegExp(r'\p{Cf}', unicode: true);

/// [title] first, then [branchLine] under it when the branch has a name of its own; [full] is both
/// in one line.
typedef ShopTitle = ({String title, String? branchLine, String full});

/// The business first, then its branch, which an owner often names only by its area ("Jayanagar").
/// When one name holds the other as whole words, that one says both. Unlike the web and the API,
/// full-width letters aren't read as plain ones: Dart has no NFKC.
ShopTitle shopTitleOf(PublicBranch branch, String localeName) {
  final isKannada = localeName == 'kn';
  final name = (isKannada ? branch.nameKn : null) ?? branch.name;
  final businessName = (isKannada ? branch.businessNameKn : null) ?? branch.businessName;
  // Judged in one script: when a part has no Kannada name, the English names decide.
  final isJudgedInKannada = isKannada && branch.nameKn != null && branch.businessNameKn != null;
  final nameWords = _wordsOf(isJudgedInKannada ? name : branch.name);
  final businessWords = _wordsOf(isJudgedInKannada ? businessName : branch.businessName);
  final isInBusiness = _holdsRun(businessWords, nameWords);
  final isInName = _holdsRun(nameWords, businessWords);
  // The same name twice: the one that has it in Kannada, where the card would say the English one.
  final isOnlyNameKannada = isKannada && branch.businessNameKn == null;
  if (isInBusiness && !(isInName && isOnlyNameKannada)) return _alone(businessName);
  if (isInName) return _alone(name);
  return (title: businessName, branchLine: name, full: '$businessName$_joiner$name');
}

ShopTitle _alone(String title) => (title: title, branchLine: null, full: title);

List<String> _wordsOf(String name) => [
  for (final word in _word.allMatches(name.replaceAll(_format, '').toLowerCase())) word[0]!,
];

/// Whether [run] stands in [words], whole and in order.
bool _holdsRun(List<String> words, List<String> run) {
  for (var start = 0; start + run.length <= words.length; start++) {
    if (Iterable<int>.generate(run.length).every((at) => words[start + at] == run[at])) return true;
  }
  return false;
}
