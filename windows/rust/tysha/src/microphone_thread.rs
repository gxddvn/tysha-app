//! Looks at the microphone at launch, after every event and once a second in case an event never came, like the timer and the
//! events of MicrophoneListener.swift. All of it on one thread of its own, in the multithreaded apartment that the audio
//! sessions of Windows need. Events only wake it: several in a row give one look. The same as MicrophoneThread.cs.
//!
//! Every callback except `on_event` of the source comes from this thread, one at a time.

use crate::audio_sessions::{AudioSessions, describe};
use crate::log;
use std::io;
use std::sync::mpsc::{Receiver, RecvTimeoutError, channel};
use std::sync::{Arc, Condvar, Mutex, MutexGuard, PoisonError};
use std::thread::{self, JoinHandle};
use std::time::{Duration, Instant};
use tysha_core::listening_tracker::ListeningChange;
use tysha_core::microphone_listener::{IMicrophoneSource, LookSource, MicrophoneListener};
use tysha_core::settings::Settings;

/// Wakes the thread for a look, from any thread.
pub type OnEvent = Arc<dyn Fn(&str) + Send + Sync>;

/// Something that went wrong, told on the looking thread.
pub type OnProblem = Arc<dyn Fn(&str) + Send + Sync>;

/// When Windows said something, and what.
pub type HearEvent = Box<dyn FnMut(&str, &str) + Send>;

/// What the thread tells, each on the thread itself.
pub struct Callbacks {
    pub on_change: Box<dyn FnMut(ListeningChange, LookSource) + Send>,
    pub on_visible: Box<dyn FnMut(bool) + Send>,
    pub on_problem: OnProblem,
    /// For the diagnosis: when and what Windows said. Called before the look that the event caused, never on a thread of
    /// Windows, which must not wait for a console.
    pub on_event: Option<HearEvent>,
    /// Called once, after the look at launch, even if it failed.
    pub on_first_look: Option<Box<dyn FnOnce() + Send>>,
}

/// How Tysha sees the microphone: the audio sessions of Windows.
pub fn audio_sessions(
    settings: Settings,
    watch_every_session: bool,
) -> impl FnMut(OnEvent, OnProblem) -> Result<AudioSessions, String> + Send {
    move |on_event, on_problem| {
        AudioSessions::new(&settings, on_event, on_problem, watch_every_session).map_err(|failure| describe(&failure))
    }
}

#[derive(Default)]
struct Noted {
    stop: bool,
    wake: bool,
    /// When and what, for `on_event`.
    events: Vec<(String, String)>,
}

#[derive(Default)]
struct Signals {
    noted: Mutex<Noted>,
    changed: Condvar,
}

impl Signals {
    fn lock(&self) -> MutexGuard<'_, Noted> {
        self.noted.lock().unwrap_or_else(PoisonError::into_inner)
    }

    /// Waits until there is something to do, or the time is over.
    fn wait(&self, longest: Duration, is_something: impl Fn(&Noted) -> bool) -> MutexGuard<'_, Noted> {
        self.changed
            .wait_timeout_while(self.lock(), longest, |noted| !is_something(noted))
            .unwrap_or_else(PoisonError::into_inner)
            .0
    }
}

/// Stops the thread and unsubscribes from Windows when dropped.
pub struct MicrophoneThread {
    signals: Arc<Signals>,
    thread: Option<JoinHandle<()>>,
    /// Closed by the thread as it ends.
    ended: Receiver<()>,
}

impl MicrophoneThread {
    /// `open` opens the way to see the microphone, on the new thread; `after_look` gets it after each look.
    pub fn start<S: IMicrophoneSource>(
        settings: &Settings,
        callbacks: Callbacks,
        open: impl FnMut(OnEvent, OnProblem) -> Result<S, String> + Send + 'static,
        after_look: impl FnMut(&mut S, LookSource) + Send + 'static,
    ) -> io::Result<Self> {
        let signals = Arc::new(Signals::default());
        let (ending, ended) = channel();
        let interval = Duration::from_secs_f64(settings.poll_interval_seconds);
        let of_thread = signals.clone();
        let thread = thread::Builder::new().name("microphone".to_string()).spawn(move || {
            run(&of_thread, interval, callbacks, open, after_look);
            drop(ending);
        })?;
        Ok(Self { signals, thread: Some(thread), ended })
    }
}

impl Drop for MicrophoneThread {
    fn drop(&mut self) {
        self.signals.lock().stop = true;
        self.signals.changed.notify_all();
        // A thread that hangs in Windows is left to the end of the program.
        if self.ended.recv_timeout(Duration::from_secs(5)) != Err(RecvTimeoutError::Timeout)
            && let Some(thread) = self.thread.take()
        {
            let _ = thread.join();
        }
    }
}

fn run<S: IMicrophoneSource>(
    signals: &Arc<Signals>,
    interval: Duration,
    callbacks: Callbacks,
    mut open: impl FnMut(OnEvent, OnProblem) -> Result<S, String>,
    mut after_look: impl FnMut(&mut S, LookSource),
) {
    let Callbacks { on_change, mut on_visible, on_problem, mut on_event, mut on_first_look } = callbacks;
    let hears_events = on_event.is_some();
    let of_events = signals.clone();
    let wake_up: OnEvent = Arc::new(move |what: &str| {
        let event = hears_events.then(|| (log::now(), what.to_string()));
        let mut noted = of_events.lock();
        noted.events.extend(event);
        noted.wake = true;
        of_events.changed.notify_all();
    });

    let mut has_failed = false;
    let source = loop {
        match open(wake_up.clone(), on_problem.clone()) {
            Ok(source) => break source,
            Err(failure) => {
                // At login the audio of Windows may not be ready yet. Without it nothing can be seen, but the headphones that
                // the last run left off must still come back, and the owner must see that the microphone is not visible, as
                // on the Mac. Told once, tried again once a second.
                if !has_failed {
                    on_problem(&format!("cannot see the microphone at all, trying again every second: {failure}"));
                    on_visible(false);
                    if let Some(first_look) = on_first_look.take() {
                        first_look();
                    }
                    has_failed = true;
                }
                if signals.wait(interval, |noted| noted.stop).stop {
                    return;
                }
            }
        }
    };

    let of_listener = on_problem.clone();
    let mut listener = MicrophoneListener::new(source, on_change, on_visible, move |problem| of_listener(problem));
    let mut look = |listener: &mut MicrophoneListener<'_, S>, why| {
        let events = std::mem::take(&mut signals.lock().events);
        if let Some(on_event) = &mut on_event {
            for (time, what) in events {
                on_event(&time, &what);
            }
        }
        listener.look(why);
        after_look(listener.source_mut(), why);
    };

    look(&mut listener, if has_failed { LookSource::Poll } else { LookSource::Launch });
    if !has_failed && let Some(first_look) = on_first_look.take() {
        first_look();
    }

    let mut next_poll = Instant::now() + interval;
    loop {
        let why = {
            let mut noted = signals.wait(next_poll.saturating_duration_since(Instant::now()), |noted| noted.stop || noted.wake);
            if noted.stop {
                break;
            }
            if std::mem::take(&mut noted.wake) { LookSource::Event } else { LookSource::Poll }
        };
        look(&mut listener, why);
        if why == LookSource::Poll {
            next_poll += interval;
            // After a long sleep of Windows: one poll, not all the missed ones.
            if next_poll < Instant::now() {
                next_poll = Instant::now() + interval;
            }
        }
    }
    // The listener ends here, and the source with it, on the thread that opened it.
}
