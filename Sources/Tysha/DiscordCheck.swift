import ApplicationServices
import TyshaCore

/// `Tysha discord …`: one action with Discord by hand, to see how that part works on its own.
@MainActor
enum DiscordCheck {
    static func run(_ command: DiscordCheckCommand, settings: Settings) async {
        let discord = DiscordHeadphones(settings: settings.discord)
        switch command {
        case .allow:
            let isAllowed = AXIsProcessTrustedWithOptions(["AXTrustedCheckOptionPrompt": true] as CFDictionary)
            Log.write("Accessibility permission: \(isAllowed ? "yes" : "not yet, macOS shows where to give it")")
        case .state:
            Log.write("state: \(await readWhenReady(discord))")
        case .off:
            _ = await readWhenReady(discord)
            Log.write("off: \(await discord.turnOff())")
        case .on:
            _ = await readWhenReady(discord)
            Log.write("on: \(await discord.turnOn())")
        case .watch:
            await discord.keepReady()
            var last: DiscordReading?
            while true {
                let reading = await discord.read()
                if reading != last { Log.write("watch: \(reading)") }
                last = reading
                try? await Task.sleep(for: .seconds(settings.pollIntervalSeconds))
            }
        }
    }

    /// Discord that has just been asked for its buttons shows them in a few seconds.
    private static func readWhenReady(_ discord: DiscordHeadphones) async -> DiscordReading {
        var reading = await discord.read()
        for _ in 0..<32 where reading.headphones == .unknown(.buttonsNotVisible) {
            try? await Task.sleep(for: .milliseconds(250))
            reading = await discord.read()
        }
        return reading
    }
}
