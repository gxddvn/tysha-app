//! Turns the sessions on all capture devices into what ListeningTracker takes. The same as MicrophoneUse.cs.

/// The states of an audio session, with the numbers of AudioSessionState in Windows.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum SessionState {
    Inactive = 0,
    Active = 1,
    Expired = 2,
}

/// What one look saw of one audio session on a capture device.
#[derive(Clone, Copy, Debug)]
pub struct CaptureSession {
    /// The process of the session; for a shared one, the process that created it.
    pub process_id: u32,
    pub is_claude: bool,
    /// None when Windows could not tell.
    pub state: Option<SessionState>,
    /// Windows said that several processes share the session (AUDCLNT_S_NO_SINGLE_PROCESS).
    pub is_shared: bool,
}

/// One value for each Claude process, in the order seen. On the Mac macOS tells this for each process itself; Windows tells
/// it for each session, and one process may have a session on each microphone.
///
/// `sessions` is every session that the look saw, Claude's and others'. `unreadable_devices` counts the capture devices
/// whose sessions could not be listed: Claude may be listening on any of them, so each gives None.
pub fn per_claude_process(sessions: impl IntoIterator<Item = CaptureSession>, unreadable_devices: usize) -> Vec<Option<bool>> {
    let mut of_processes: Vec<(u32, Option<bool>)> = Vec::new();
    for session in sessions {
        if !session.is_claude {
            continue;
        }
        let now = session.state.map(|state| state == SessionState::Active);
        match of_processes.iter_mut().find(|(process, _)| *process == session.process_id) {
            None => of_processes.push((session.process_id, now)),
            // Active on any microphone wins; otherwise one session that could not be read makes it unknown.
            Some((_, before)) if *before != Some(true) && now != Some(false) => *before = now,
            Some(_) => {}
        }
    }
    let unknown = std::iter::repeat_n(None, unreadable_devices);
    of_processes.into_iter().map(|(_, now)| now).chain(unknown).collect()
}
