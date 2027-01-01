// Whether a result is open, from its search answer (03 §4.7, ST-097), as the web's card-hours.ts.

/// Part of a day, "HH:mm" in Bengaluru; "24:00" ends a day.
typedef OpenInterval = ({String opensAt, String closesAt});

final _clock = RegExp(r'^(([01]\d|2[0-3]):[0-5]\d|24:00)$');

/// The API's `openNow` decides; [today], in order, only adds when that changes.
class CardHours {
  const CardHours({required this.isOpen, required this.today});

  final bool isOpen;
  final List<OpenInterval> today;
}

/// The hours of a card, or null when the API sends no state: hours not provided. Intervals of
/// another shape are left out, so the card says less, never something wrong.
CardHours? cardHoursOf(Map<String, dynamic> card) {
  final isOpen = card['openNow'];
  if (isOpen is! bool) return null;
  final sent = card['todayHours'];
  return CardHours(
    isOpen: isOpen,
    today: [if (sent is List<dynamic>) ...sent.map(_intervalOf).nonNulls],
  );
}

OpenInterval? _intervalOf(Object? value) => switch (value) {
  {'opensAt': final String opensAt, 'closesAt': final String closesAt}
      when _clock.hasMatch(opensAt) && _clock.hasMatch(closesAt) =>
    (opensAt: opensAt, closesAt: closesAt),
  _ => null,
};
