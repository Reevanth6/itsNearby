// The checks every reader of an API answer makes of a field before it is shown (CS-17).

bool isText(Object? value) => value is String && value.isNotEmpty;

/// Text that says something: an empty one is as good as none.
String? textOrNull(Object? value) => isText(value) ? value as String : null;

/// A finite number that isn't negative: a distance, a radius, an amount, a rating. JSON can hold
/// 1e400, which Dart reads as infinity.
bool isNonNegative(Object? value) => value is num && value.isFinite && value >= 0;

/// Absent, null, or as [isValid] says: the API leaves out what it has nothing to say of.
bool isOptional(Object? value, bool Function(Object? present) isValid) =>
    value == null || isValid(value);
