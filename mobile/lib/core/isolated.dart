/// Unicode's first strong isolate and its end: what is between them is laid out by itself.
const _isolate = '\u2068';
const _endOfIsolate = '\u2069';

/// A text that a provider wrote, to stand in a line with others (S-84 and S-17, as the web's
/// `<bdi>`): a right-to-left mark in it can't turn round the distance or the words beside it. Not
/// needed for a text in a line of its own.
String isolated(String providerText) => '$_isolate$providerText$_endOfIsolate';
