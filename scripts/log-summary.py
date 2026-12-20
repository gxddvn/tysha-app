#!/usr/bin/python3
"""Sums up the log of Tysha: dictations, delays, problems, restarts. Only reads.

  scripts/log-summary.py                               everything that the log still has
  scripts/log-summary.py --since "2026-12-20 12:30"    from then on, the same for --until
  scripts/log-summary.py --all                         also one line for every dictation
  scripts/log-summary.py some.log                      another log instead of the installed Tysha's

The whole log is always read, and --since only hides what is earlier: a dictation makes sense only with what was before.
"""
import argparse
import re
import statistics
from datetime import datetime, timedelta
from pathlib import Path

# The same as `pauseSeconds` in Settings.swift: a shorter silence does not end a dictation.
PAUSE = timedelta(seconds=1.5)
# Usually 0.14–0.17 s and 1.6–1.7 s.
SLOW_OFF = timedelta(seconds=0.5)
SLOW_BACK = timedelta(seconds=2.5)
# An ordinary dictation takes less than a minute. A longer one may be a voice conversation with Claude.
LONG = timedelta(minutes=3)

LOGS = [Path.home() / "Library/Logs" / name for name in ("Tysha.old.log", "Tysha.log")]
LINE = re.compile(r"(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d\.\d{3}) (.*)")
NOT_RUNNING = "Discord is not running"


class Dictation:
    def __init__(self, start):
        self.start = start
        self.end = None  # The last time Claude stopped, perhaps only for a pause.
        self.pauses = 0  # Shorter than PAUSE.
        self.answers = []  # What "turn off" said, in order.
        self.off = None
        self.back = None
        self.owner_turned_on = False
        self.is_continued = False  # The next dictation began before the headphones were back.
        self.is_cut = False  # By a stop or a restart of Tysha.
        self.is_press_back_late = False  # Tysha pressed, and Discord did not show it at once.
        self.is_paused = False  # By the owner, and not resumed before its end.
        self.had_pause = False

    @property
    def outcome(self):
        if self.owner_turned_on:
            return "the owner turned them on"
        if self.back:
            return "off and back"
        if self.is_continued:
            return "off until the end of the next one"
        if not self.end and not self.is_cut:
            return "still going on"
        if self.off:
            return "off, NOT back"
        if self.is_paused:
            return "Tysha was paused"
        last = self.answers[-1] if self.answers else "no answer"
        for sign, outcome in (
            ("The owner's choice", "already off, left alone"),
            ("not in voice", "not in voice"),
            (NOT_RUNNING, "Discord not running"),
        ):
            if sign in last:
                return outcome
        return "cut by a restart" if self.is_cut else "NOT turned off: " + last

    @property
    def off_delay(self):
        """None when Tysha had to wait for something, for example until the owner entered a channel or resumed it."""
        return self.off - self.start if self.off and len(self.answers) == 1 and not self.had_pause else None

    @property
    def back_delay(self):
        return self.back - self.end if self.back and self.end and not self.is_cut and not self.had_pause else None

    @property
    def length(self):
        return self.end - self.start if self.end else None


class Summary:
    def __init__(self):
        self.dictations = []
        self.starts = []  # (time, what was before)
        self.problems = []  # (time, what)
        self.by_hand = []  # The owner has switched the headphones during a dictation or right after it.
        self.pauses = []  # [from, to], without the end while it lasts.
        self.unsaved_pause_end = None  # A start after a pause, until the next line tells whether the pause goes on.
        self.times = []
        self.polls = []  # macOS sent no event about the microphone.
        self.current = None
        self.turned_off = None  # The dictation that owes the headphones to the owner.
        self.stopped = None
        self.is_stopped_by_owner = False  # From the menu.
        self.is_running = False

    @property
    def is_paused(self):
        return bool(self.pauses) and not self.pauses[-1][1]

    def read(self, text):
        for line in text.splitlines():
            match = LINE.fullmatch(line)
            if match:
                self.times.append(datetime.strptime(match[1], "%Y-%m-%d %H:%M:%S.%f"))
                self.add(self.times[-1], match[2])
            elif line.strip():
                before = self.times[-1] if self.times else datetime.min
                self.problems.append((before, "not a line of Tysha: " + line.strip()))

    def add(self, time, text):
        if self.unsaved_pause_end and not text.startswith("still paused by the owner"):
            self.pauses[-1][1] = self.unsaved_pause_end
        self.unsaved_pause_end = None
        if re.fullmatch(r"Tysha \S+ started, .*", text):
            self.tysha_started(time)
        elif text == "Tysha stopped":
            self.cut()
            self.stopped, self.is_running = time, False
        elif text == "the owner quits Tysha from the menu":
            self.is_stopped_by_owner = True
        elif text.startswith(("paused by the owner", "still paused by the owner")):
            if not self.is_paused:
                self.pauses.append([time, None])
            if self.current and (not self.current.end or time - self.current.end < PAUSE):
                self.current.is_paused = self.current.had_pause = True
        elif text == "resumed by the owner":
            if self.is_paused:
                self.pauses[-1][1] = time
            if self.current and not self.current.end:
                self.current.is_paused = False
        elif text.startswith("another Tysha is already running"):
            pass
        elif text.startswith("the last run turned the headphones off"):
            # Its first lines may already be gone from the log.
            self.turned_off = self.turned_off or Dictation(time)
            if "too long ago" in text:
                self.problems.append((time, "the headphones stayed off: " + text))
                self.turned_off = None
        elif text.startswith("Claude started listening"):
            self.claude_started(time, is_launch="(launch)" in text)
            if "(poll)" in text:
                self.polls.append(time)
        elif text.startswith("Claude stopped listening"):
            if self.current:
                self.current.end = time
            if "(poll)" in text:
                self.polls.append(time)
        elif text.startswith("turn off: "):
            self.turn_off(time, text[len("turn off: ") :])
        elif text.startswith("turn on: "):
            self.turn_on(time, text[len("turn on: ") :])
        elif text.startswith("look: headphones on. The owner's choice"):
            self.owner_turned_on(time, "the owner turned them on while Tysha kept them off")
        elif text not in ("look: headphones on", "look: headphones off", "Accessibility permission: yes"):
            self.problems.append((time, text))

    def tysha_started(self, time):
        if self.is_running:
            before = "NO stop before it: a crash, kill or power off"
            self.problems.append((time, "started again without a stop"))
        elif self.stopped:
            who = " by the owner" if self.is_stopped_by_owner else ""
            before = f"stopped{who} {duration(time - self.stopped)} earlier"
        else:
            before = "nothing before it in the log"
        self.cut()
        self.starts.append((time, before))
        self.is_running, self.is_stopped_by_owner = True, False
        self.unsaved_pause_end = time if self.is_paused else None

    def cut(self):
        if self.current and (not self.current.end or self.turned_off is self.current):
            self.current.is_cut = True
        self.current = None

    def claude_started(self, time, is_launch):
        last = self.dictations[-1] if self.dictations else None
        if last and is_launch and last.is_cut and not last.end:
            self.current = last  # It went on while Tysha was starting again.
        elif self.current and self.current.end and time - self.current.end < PAUSE:
            self.current.end = None
            self.current.pauses += 1
        else:
            self.current = Dictation(time)
            self.current.is_paused = self.current.had_pause = self.is_paused
            self.dictations.append(self.current)

    def owner_turned_on(self, time, how):
        self.by_hand.append((time, how))
        if self.turned_off:
            self.turned_off.owner_turned_on = True
        self.turned_off = None

    def turn_off(self, time, answer):
        dictation = self.current
        if not dictation:
            self.problems.append((time, "turned off without a dictation"))
            return
        dictation.answers.append(answer)
        if answer.startswith(("done", "pressed")) or answer == "nothing pressed, already so":
            if self.turned_off and self.turned_off is not dictation:
                self.turned_off.is_continued = True
            self.turned_off = dictation
            dictation.back = None
            if answer.startswith("pressed"):
                self.problems.append((time, "turn off: " + answer))
            else:
                dictation.off = time
        elif "The owner's choice" in answer:
            if self.turned_off:
                self.problems.append((time, "off because of Tysha, but taken for the owner's choice"))
                self.turned_off = None
        elif "not in voice" in answer:
            if self.turned_off:
                self.owner_turned_on(time, "already on at the next dictation")
        elif NOT_RUNNING not in answer:
            self.problems.append((time, "turn off: " + answer))
        # Either Discord was starting just then, or the answer before was wrong.
        if len(dictation.answers) > 1 and NOT_RUNNING in dictation.answers[-2]:
            self.problems.append((time, f'"{NOT_RUNNING}", and {duration(time - dictation.start)} after the start: {answer}'))

    def turn_on(self, time, answer):
        if not answer.startswith("done") and answer != "nothing pressed, already so":
            self.problems.append((time, "turn on: " + answer))
            if self.turned_off and answer.startswith("pressed"):
                self.turned_off.is_press_back_late = True
            return
        if not self.turned_off:
            self.problems.append((time, "TURNED ON WHAT TYSHA HAD NOT TURNED OFF"))
        elif answer.startswith("done") or self.turned_off.is_press_back_late:
            self.turned_off.back = time
        else:
            self.owner_turned_on(time, "already on when Tysha wanted to put them back")
        self.turned_off = None

    # MARK: - The report

    def report(self, since, until, with_all):
        def chosen(items, time=lambda item: item[0]):
            return [item for item in items if since <= time(item) <= until]

        times = chosen(self.times, lambda time: time)
        if not times:
            print("There is nothing in the log for this time.")
            return
        dictations = chosen(self.dictations, lambda dictation: dictation.start)
        print(f"from {seconds(times[0])} to {seconds(times[-1])}, {len(times)} lines\n")

        print(f"dictations: {len(dictations)}")
        for outcome, number in count(dictation.outcome for dictation in dictations):
            print(f"  {number:4}  {outcome}")
        pauses = sum(dictation.pauses for dictation in dictations)
        print(f"pauses shorter than {duration(PAUSE)}, which do not end a dictation: {pauses}")
        print("\nby day:")
        for day, number in sorted(count(f"{dictation.start:%Y-%m-%d}" for dictation in dictations)):
            print(f"  {day}  {number}")

        print("\ndelays, s:                        min  median     max")
        self.print_delays("from the start to off", [dictation.off_delay for dictation in dictations])
        self.print_delays("from the end to back on", [dictation.back_delay for dictation in dictations])

        slow = [
            (dictation.start, f"slow: {name} {duration(delay)}")
            for dictation in dictations
            for name, delay, limit in (
                ("off after", dictation.off_delay, SLOW_OFF),
                ("back after", dictation.back_delay, SLOW_BACK),
            )
            if delay and delay > limit
        ]
        wrong = [(d.start, d.outcome) for d in dictations if "NOT" in d.outcome]
        print_list("problems", sorted(chosen(self.problems) + slow + wrong))
        print_list("switched by hand, ask the owner why", chosen(self.by_hand))
        pauses = [(start, f"for {duration(end - start)}" if end else "not resumed yet") for start, end in self.pauses]
        print_list("paused by the owner", chosen(pauses))
        long = [d for d in dictations if d.length and d.length > LONG]
        print_list("long, perhaps a conversation", [(d.start, duration(d.length)) for d in long])
        print_list("starts of Tysha", chosen(self.starts))
        polls = chosen(self.polls, lambda time: time)
        print(f"\nno event from macOS, found by the check once a second: {len(polls)}")

        if with_all:
            print("\nevery dictation:             length     off    back")
            for d in dictations:
                cells = "".join(f"{duration(value) if value else '-':>8}" for value in (d.length, d.off_delay, d.back_delay))
                print(f"  {seconds(d.start)}  {cells}  {d.outcome}")

    @staticmethod
    def print_delays(name, delays):
        values = [delay.total_seconds() for delay in delays if delay]
        cells = [f"{f(values):8.3f}" for f in (min, statistics.median, max)] if values else ["none"]
        print(f"  {name:25} {''.join(cells)}   ({len(values)} measured)")


def print_list(title, items):
    print(f"\n{title}: {len(items)}")
    for time, text in items:
        print(f"  {seconds(time)}  {text}")


def count(values):
    numbers = {}
    for value in values:
        numbers[value] = numbers.get(value, 0) + 1
    return sorted(numbers.items(), key=lambda item: -item[1])


def seconds(time):
    return f"{time:%Y-%m-%d %H:%M:%S}"


def duration(value):
    total = value.total_seconds()
    if total < 60:
        return f"{total:.2f} s"
    minutes = int(total // 60)
    return f"{minutes // 60} h {minutes % 60} min" if minutes >= 60 else f"{minutes} min {int(total % 60)} s"


def moment(text):
    return datetime.fromisoformat(text)


def main():
    parser = argparse.ArgumentParser(description="Sums up the log of Tysha. Only reads.")
    parser.add_argument("logs", nargs="*", type=Path, help="the older first; by default those of the installed Tysha")
    parser.add_argument("--since", type=moment, default=datetime.min, metavar="TIME", help='like "2026-12-20 12:30"')
    parser.add_argument("--until", type=moment, default=datetime.max, metavar="TIME")
    parser.add_argument("--all", action="store_true", help="also one line for every dictation")
    arguments = parser.parse_args()

    summary = Summary()
    for log in arguments.logs or [log for log in LOGS if log.exists()]:
        summary.read(log.read_text(encoding="utf-8", errors="replace"))
    summary.report(arguments.since, arguments.until, arguments.all)


if __name__ == "__main__":
    main()
