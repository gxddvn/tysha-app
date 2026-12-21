// The main process of the fake Discord (DM-CORE-006). Electron, like Discord, renamed to Discord.exe by the workflow.
// Like Discord, closing the window only hides it: Discord stays in the tray. The check drives it through a named pipe,
// one command per line, one answer per line, and reads what happened from the log.
'use strict';

const { app, BrowserWindow } = require('electron');
const fs = require('fs');
const net = require('net');
const path = require('path');

const pipeName = '\\\\.\\pipe\\tysha-fake-discord';
const argumentsOfApp = process.argv.slice(1);
const startHidden = argumentsOfApp.includes('--start-hidden');
const logArgument = argumentsOfApp.find((each) => each.startsWith('--log='));
const logPath = logArgument ? logArgument.slice('--log='.length) : path.join(app.getPath('temp'), 'fake-discord.log');

let window = null;
let quitting = false;

function log(line) {
  const text = `${new Date().toISOString()} ${line}`;
  fs.appendFileSync(logPath, text + '\n');
  process.stdout.write(text + '\n');
}

function facts() {
  if (!window) return { window: false };
  return {
    window: true,
    visible: window.isVisible(),
    minimized: window.isMinimized(),
    focused: window.isFocused(),
    handle: window.getNativeWindowHandle().readBigUInt64LE(0).toString(),
  };
}

async function page(code) {
  return window.webContents.executeJavaScript(code);
}

async function command(line) {
  const [word, argument] = line.trim().split(/\s+/);
  switch (word) {
    case 'state':
      return { page: JSON.parse(await page('window.fake.state()')), ...facts() };
    case 'show':
      window.show();
      break;
    case 'focus':
      window.show();
      window.focus();
      window.moveTop();
      break;
    case 'hide':
      window.hide();
      break;
    case 'minimize':
      window.minimize();
      break;
    case 'restore':
      if (window.isMinimized()) window.restore();
      window.show();
      break;
    case 'reset':
      await page('window.fake.reset()');
      break;
    case 'voice':
      await page(`window.fake.voice(${argument === 'on'})`);
      break;
    case 'red':
      await page(`window.fake.red(${argument === 'on'})`);
      break;
    case 'mute':
      await page('window.fake.mute()');
      break;
    case 'press':
      await page('window.fake.press()');
      break;
    case 'quit':
      quitting = true;
      setTimeout(() => app.quit(), 50);
      break;
    default:
      return { error: `unknown command ${word}` };
  }
  return { done: word, ...facts() };
}

function listen() {
  const server = net.createServer((connection) => {
    let buffer = '';
    connection.setEncoding('utf8');
    connection.on('data', async (chunk) => {
      buffer += chunk;
      let end;
      while ((end = buffer.indexOf('\n')) >= 0) {
        const line = buffer.slice(0, end);
        buffer = buffer.slice(end + 1);
        let answer;
        try {
          answer = await command(line);
        } catch (failure) {
          answer = { error: String(failure) };
        }
        connection.write(JSON.stringify(answer) + '\n');
      }
    });
    connection.on('error', () => {});
  });
  server.on('error', (failure) => log(`pipe failed: ${failure}`));
  server.listen(pipeName, () => log(`listening on ${pipeName}`));
}

app.whenReady().then(() => {
  log(`started, electron ${process.versions.electron}, chrome ${process.versions.chrome}, pid ${process.pid}, `
    + `${startHidden ? 'hidden' : 'shown'}`);
  window = new BrowserWindow({
    width: 1000,
    height: 700,
    show: !startHidden,
    title: 'Fake Discord',
    // Discord keeps working in the background: its voice must not wait for a timer of a hidden page.
    webPreferences: { backgroundThrottling: false, contextIsolation: true, sandbox: true },
  });
  window.on('close', (event) => {
    if (quitting) return;
    event.preventDefault();
    window.hide();
    log('window closed to the tray');
  });
  for (const name of ['show', 'hide', 'minimize', 'restore', 'focus', 'blur']) {
    window.on(name, () => log(`window ${name}`));
  }
  window.webContents.on('console-message', (event, level, message) => {
    log(`page ${event.message === undefined ? message : event.message}`);
  });
  window.webContents.on('render-process-gone', (event, details) => log(`page gone: ${details.reason}`));
  app.on('child-process-gone', (event, details) => log(`child process gone: ${details.type} ${details.reason}`));
  window.loadFile(path.join(__dirname, 'index.html'));
  listen();
});

app.on('window-all-closed', () => app.quit());
