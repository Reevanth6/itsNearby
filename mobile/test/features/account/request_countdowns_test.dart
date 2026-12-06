import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/features/account/request_countdowns.dart';

void main() {
  late DateTime now;
  late RequestCountdowns countdowns;

  setUp(() {
    now = DateTime.utc(2026, 12, 6, 10);
    countdowns = RequestCountdowns(() => now);
  });

  test('no request waits until told to', () {
    expect(SignInRequest.values.map(countdowns.secondsLeft), everyElement(0));
    expect(countdowns.isAnyWaiting, isFalse);
  });

  test('a wait counts down in whole seconds, rounded up, from the clock', () {
    countdowns.holdFor(SignInRequest.verify, const Duration(seconds: 20));

    expect(countdowns.secondsLeft(SignInRequest.verify), 20);
    now = now.add(const Duration(milliseconds: 19001));
    expect(countdowns.secondsLeft(SignInRequest.verify), 1);
    now = now.add(const Duration(milliseconds: 999));
    expect(countdowns.secondsLeft(SignInRequest.verify), 0);
    expect(countdowns.isAnyWaiting, isFalse);
  });

  test('each request waits on its own (03 §4.3)', () {
    countdowns.holdUntil(SignInRequest.resend, now.add(const Duration(seconds: 30)));

    expect(countdowns.secondsLeft(SignInRequest.resend), 30);
    expect(countdowns.secondsLeft(SignInRequest.verify), 0);
    expect(countdowns.isAnyWaiting, isTrue);
  });

  test('a paused app catches up: the wait is read from the clock, not counted', () {
    countdowns.holdFor(SignInRequest.send, const Duration(seconds: 60));

    now = now.add(const Duration(minutes: 5));

    expect(countdowns.secondsLeft(SignInRequest.send), 0);
  });
}
