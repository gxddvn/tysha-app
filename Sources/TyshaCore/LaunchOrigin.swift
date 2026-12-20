/// How this process was started.
public enum LaunchOrigin {
    /// Whether Tysha was opened like any other app: from Finder, from Spotlight or with `open`.
    ///
    /// macOS then calls the process `application.<bundle ID>.<numbers>`, and a job of `launchd` by its label. Apple does
    /// not document the first name, so only an exact match counts: a process of `launchd` must never take itself for an
    /// app, or it would ask for another one and end, again and again.
    public static func isOpenedAsApp(environment: [String: String], bundleID: String) -> Bool {
        environment["XPC_SERVICE_NAME"]?.hasPrefix("application.\(bundleID).") == true
    }
}
