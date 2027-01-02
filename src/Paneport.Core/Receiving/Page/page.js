// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The page that sends a game's folder or a zip to the phone. One loop makes one request at a time,
// and each answer says what comes next. The phone checks everything again, so the page only has to
// send what it is asked for.
"use strict";

// The phone refuses a larger part and a larger list. The number of files in a part is the page's
// own limit, so that a part of small files is not slow to put together.
const PART_BYTES = 8 * 1024 * 1024;
const PART_FILES = 256;
const LIST_BYTES = 32 * 1024 * 1024;
const LIST_FILES = 200000;
// A browser looks a chosen file up when its size is first asked for, which takes seconds for
// thousands of files. So the list is made in portions, and the page says between them how far it
// is.
const PORTION = 500;

// In the tab's own store, so that a page that is loaded again keeps the session and no other tab
// gets it.
const SESSION = "paneport-session";
const ARCHIVES = /\.(7z|rar|iso|tar|gz)$/i;
// A folder from a Mac with a picture of its own holds this file. Windows refuses its name, and it is
// no file of the game.
const MAC_ICON = /(^|\/)Icon\r$/;

const find = (id) => document.getElementById(id);
const sleeps = (ms) => new Promise((resolve) => setTimeout(resolve, ms));
// A number for one choice of the player, by which the phone knows a list of it that has arrived already. Unlike
// randomUUID, this is there without a secure context.
const choiceNumber = () =>
  Array.from(crypto.getRandomValues(new Uint8Array(8)), (byte) => byte.toString(16).padStart(2, "0")).join("");
// Lets the page show what has changed. A timer would be held back for a second in a tab that is
// hidden.
const breathes = () => new Promise((resolve) => {
  const channel = new MessageChannel();
  channel.port1.addEventListener("message", resolve, { once: true });
  channel.port1.start();
  channel.port2.postMessage(null);
});

let words = {};
let secret = remembered();

// The folder or zip that this page sends, or null. Beside it: whether its list went to the phone,
// the number that the phone gave that list, whether the phone asked the player about it, and the
// next part, which is read ahead.
let chosen = null;
let sent = false;
let mine = 0;
let asked = false;
let ahead = null;

// A sentence that stays until the player does something, such as why a folder was refused.
let said = null;
// The last such sentence about what the phone has in part, which goes once it has that no more.
let partial = null;
// Where the phone refused the last part, so that the same refusal twice is not answered at once.
let refusedAt = null;
// Set while the page waits for a code.
let giveCode = null;
// While a folder is read: the number of files so far.
let reading = null;
// What the page shows: which part of it, the sentence over it, and the answer whose numbers it
// shows.
const shown = { view: null, note: null, answer: {} };
let wake = () => {};

function text(key, values = {}) {
  return words[key].replace(/\{(\w+)\}/g, (all, name) => values[name] ?? all);
}

// As the app writes sizes: steps of 1,000 and one decimal. 999.96 would read 1000.0, so it moves up
// a unit.
function size(bytes) {
  if (bytes < 1000) {
    return `${bytes} B`;
  }
  const units = ["KB", "MB", "GB", "TB"];
  let value = bytes;
  let unit = -1;
  do {
    value /= 1000;
    unit++;
  } while (value >= 999.95 && unit < units.length - 1);
  return `${value.toFixed(1)} ${units[unit]}`;
}

function remembered() {
  try {
    return sessionStorage.getItem(SESSION) ?? "";
  } catch {
    return "";
  }
}

// A browser that keeps nothing for this page asks for the code again after it was loaded again.
function keep(value) {
  secret = value;
  try {
    sessionStorage.setItem(SESSION, value);
  } catch {
    return;
  }
}

// One request. Null means no answer: the phone was not reached, took too long or said something
// else.
async function ask(method, path, body, limit) {
  try {
    const response = await fetch(path, {
      method,
      body,
      cache: "no-store",
      headers: { "Paneport-Session": secret },
      signal: AbortSignal.timeout(limit),
    });
    const answer = await response.json();
    return typeof answer?.step === "string" ? answer : null;
  } catch {
    return null;
  }
}

const state = () => ask("GET", "/state", undefined, 10000);

// Waits for the time to pass, or for the player to choose something. Without a time it waits for
// the player.
function rest(ms) {
  return new Promise((resolve) => {
    const timer = ms === undefined ? undefined : setTimeout(resolve, ms);
    wake = () => {
      clearTimeout(timer);
      resolve();
    };
  });
}

function paint(view, note, answer) {
  shown.view = view;
  shown.note = note;
  // Beside the buttons every answer counts. Elsewhere one without a name, such as a list refused
  // for lack of room, leaves the name and the numbers of the folder where they are.
  if (answer && (answer.name || view === "choose")) {
    shown.answer = answer;
  }
  draw();
}

// A line is set only when it changes, so that a screen reader does not say it again with each
// answer.
function line(id, value) {
  const element = find(id);
  element.hidden = !value;
  if (element.textContent !== value) {
    element.textContent = value;
  }
}

function draw() {
  const { view, note, answer } = shown;
  const amounts = { have: size(answer.have ?? 0), total: size(answer.total ?? 0) };
  find("code").hidden = view !== "code";
  find("choose").hidden = view !== "choose" || reading !== null;
  find("transfer").hidden = view !== "transfer";
  find("done").hidden = view !== "done";
  line("note", note ?? "");
  line("reading", reading === null ? "" : text("readingFolder", { count: reading }));
  // A zip is chosen with another button than a folder, so the sentence says which it was.
  const unfinished = answer.zip
    ? text("unfinishedZip", { name: answer.name, ...amounts })
    : text("unfinished", { name: answer.name, ...amounts });
  // A transfer of which nothing has arrived gives way to any other, so it is not spoken of.
  line("unfinished", view === "choose" && answer.have > 0 && note !== text("otherFolder", { name: answer.name })
    ? unfinished
    : "");
  line("name", answer.name ?? "");
  find("bar").value = answer.total > 0 ? (answer.have ?? 0) / answer.total : 0;
  line("sending", note === null ? text("sending", amounts) : "");
  line("arrived", answer.name ?? "");
}

// Forgets the folder, so that the page asks for one again. The sentence says why.
function letGo(sentence) {
  chosen = null;
  ahead = null;
  sent = false;
  mine = 0;
  asked = false;
  said = sentence;
}

// The loop: it shows what an answer says and gives the next answer, or nothing once everything has
// arrived.
async function turn(answer) {
  if (answer === null) {
    return unreached();
  }
  if (answer.secret) {
    keep(answer.secret);
  }

  switch (answer.error) {
    // The step of the answer, or the room that it lacks, says what to do about these.
    case undefined:
    case "busy":
    case "noSession":
    case "position":
      break;
    case "noList":
      mine = 0;
      break;
    case "noSpace":
      if (!answer.short) {
        await rest(2000);
        return state();
      }
      break;
    case "wrongCode":
      said = text("wrongCode", { left: answer.left });
      break;
    case "programRuns":
      return later(text("programRuns"), answer);
    case "failed":
      return later(text("failed"), answer);
    case "badName":
      letGo(text("badName", { name: answer.file }));
      break;
    case "sameNames":
      letGo(text("sameNames", { name: answer.file }));
      break;
    case "pathTooLong":
      letGo(text("pathTooLong", { name: answer.file }));
      break;
    case "noProgram":
      letGo(text("noProgram"));
      break;
    case "tooManyFiles":
      letGo(text("tooManyFiles"));
      break;
    case "otherFolder":
      partial = text("otherFolder", { name: answer.name });
      letGo(partial);
      break;
    case "badList":
      letGo(text("badList"));
      break;
    default:
      return unreached();
  }

  switch (answer.step) {
    case "code":
      return askCode();
    case "busy":
      paint(null, text("busy"), answer);
      await rest(2000);
      return state();
    case "done":
      letGo(null);
      paint("done", null, answer);
      return undefined;
    case "choose":
    case "asking":
    case "receiving":
      break;
    default:
      return unreached();
  }

  // A folder that was just chosen goes to the phone first: what the answer says is about an older
  // list.
  if (chosen && !sent) {
    return postList();
  }
  if (chosen && asked && answer.step === "choose") {
    partial = text("kept");
    letGo(partial);
  }

  const current = chosen !== null && mine !== 0 && answer.list === mine;
  if (current && answer.step === "asking") {
    asked = true;
    paint("transfer", text("answerOnPhone"), answer);
    await rest(2000);
    return state();
  }
  if (!chosen && !(answer.have > 0) && said === partial) {
    said = null;
  }
  // With no folder here and nothing on the phone, the room that was missing is that of a folder that
  // was let go.
  if (answer.short && (chosen || answer.have > 0)) {
    // Why the last folder was let go says more than the room, which is that of the unfinished one.
    paint(chosen ? "transfer" : "choose", said ?? text("noRoom", { size: size(answer.short) }), answer);
    await rest(2000);
    return state();
  }
  if (!chosen) {
    paint("choose", said, answer);
    // With nothing on the phone only the player can change something here. What the phone has in part
    // can be deleted there.
    await rest(answer.step === "choose" && !answer.name ? undefined : 2000);
    return chosen ? postList() : state();
  }
  if (!current) {
    return postList();
  }
  // The list is received, so a question about it was answered with yes.
  asked = false;
  if (answer.at >= answer.total) {
    // Everything is there and nothing arrived, so the phone's last step failed, and the list again makes it try
    // once more. The step may only have taken long, so the phone is asked first.
    paint("transfer", text("failed"), answer);
    await rest(10000);
    const now = await state();
    return now?.step === "receiving" && now.list === mine && now.at >= now.total ? postList() : now;
  }
  if (!(answer.at < answer.until)) {
    await rest(2000);
    return state();
  }
  if (answer.error === "position") {
    const again = answer.at === refusedAt;
    refusedAt = answer.at;
    if (again) {
      await rest(2000);
    }
  } else {
    refusedAt = null;
  }
  return sendPart(answer);
}

async function unreached() {
  paint(shown.view, text("cutOff"));
  await rest(2000);
  return state();
}

// The phone says that it cannot go on now: it is asked again after a while.
async function later(sentence, answer) {
  paint(chosen ? "transfer" : shown.view, sentence, answer);
  await rest(10000);
  return state();
}

async function askCode() {
  // A new session numbers its lists anew, so the folder goes to the phone again.
  keep("");
  sent = false;
  mine = 0;
  asked = false;
  ahead = null;
  paint("code", said);
  // Empty at each question: a refused code is neither in the way of the next one nor sent again by
  // pressing Enter.
  find("digits").value = "";
  find("digits").focus();
  const code = await new Promise((resolve) => {
    giveCode = resolve;
  });
  said = null;
  return ask("POST", "/code", JSON.stringify({ code }), 10000);
}

async function postList() {
  const folder = chosen;
  // The player can let the folder go while the page waits.
  if (!folder) {
    return state();
  }
  sent = true;
  mine = 0;
  asked = false;
  ahead = null;
  paint("transfer", null, { name: folder.name, have: 0, total: folder.total });
  const answer = await ask("POST", "/list", folder.list, 120000);
  // What the phone says of a list that was let go is of no use.
  if (chosen !== folder) {
    return state();
  }
  // A refusal can name the list that the phone had before, which is not the one of this folder.
  if (answer && !answer.error && (answer.step === "receiving" || answer.step === "asking")) {
    mine = answer.list;
  }
  return answer;
}

// Puts the bytes from a position together: at most one part, not past what is missing, and not too
// many files.
function read(folder, from, until) {
  const { files, paths, starts } = folder;
  let low = 0;
  let high = files.length;
  while (low < high) {
    const middle = (low + high) >> 1;
    if (starts[middle] + files[middle].size <= from) {
      low = middle + 1;
    } else {
      high = middle;
    }
  }

  const most = Math.min(until, from + PART_BYTES);
  const slices = [];
  let to = from;
  for (let i = low; i < files.length && to < most && slices.length < PART_FILES; i++) {
    if (files[i].size === 0) {
      continue;
    }
    const end = Math.min(starts[i] + files[i].size, most);
    slices.push([paths[i], files[i].slice(to - starts[i], end - starts[i])]);
    to = end;
  }

  // The bytes are read here and not by fetch, so that a file that cannot be read is not taken for a
  // lost connection. Its path comes in place of the bytes then: the failure of a part that is read
  // ahead is looked at only when the part is wanted. Each slice is read by itself: a browser reads
  // the slices of one blob one after another, which is slower.
  const bytes = Promise.all(slices.map(async ([path, slice]) => {
    const piece = await slice.arrayBuffer().catch(() => null);
    if (piece?.byteLength !== slice.size) {
      throw path;
    }
    return piece;
  })).then((pieces) => new Blob(pieces), (path) => path);
  return { folder, from, to, bytes };
}

async function sendPart(answer) {
  const folder = chosen;
  if (!folder) {
    return state();
  }
  const ready = ahead?.folder === folder && ahead.from === answer.at && ahead.to <= answer.until;
  const part = ready ? ahead : read(folder, answer.at, answer.until);
  ahead = null;
  paint("transfer", null, answer);
  const bytes = await part.bytes;
  if (chosen !== folder) {
    return state();
  }
  if (typeof bytes === "string") {
    letGo(text("fileChanged", { name: bytes }));
    return state();
  }
  const answered = ask("POST", `/data?list=${mine}&at=${answer.at}`, bytes, 60000);
  if (part.to < answer.until) {
    ahead = read(folder, part.to, answer.until);
  }
  return answered;
}

// Takes what the player chose. The list is made once, here.
async function take(kind, name, files, paths, folders) {
  said = null;
  shown.note = null;
  files = files.filter((file, i) => !MAC_ICON.test(paths[i]));
  paths = paths.filter((path) => !MAC_ICON.test(path));
  if (files.length === 0) {
    refuse(text("noProgram"));
    return;
  }
  if (files.length + folders.length > LIST_FILES) {
    refuse(text("tooManyFiles"));
    return;
  }
  const starts = [];
  const entries = [];
  let total = 0;
  for (let i = 0; i < files.length; i++) {
    if (i > 0 && i % PORTION === 0) {
      // A dropped folder has counted its files already, and the number does not go back.
      reading = Math.max(reading ?? 0, i);
      draw();
      await breathes();
    }
    starts.push(total);
    total += files[i].size;
    entries.push({ path: paths[i], size: files[i].size, time: files[i].lastModified });
  }
  reading = null;
  const list = new Blob([JSON.stringify({ kind, name, choice: choiceNumber(), files: entries, folders })]);
  if (list.size > LIST_BYTES) {
    refuse(text("tooManyFiles"));
    return;
  }
  chosen = { name, files, paths, starts, total, list };
  sent = false;
  // At once, also while a request for the folder before is still under way.
  paint(shown.view === "choose" ? "transfer" : shown.view, shown.note, { name, total });
  wake();
}

async function takeFile(file) {
  if (/\.zip$/i.test(file.name)) {
    await take("zip", file.name, [file], [file.name], []);
  } else {
    refuse(ARCHIVES.test(file.name) ? text("otherArchive") : text("onlyOne"));
  }
}

function refuse(sentence) {
  said = sentence;
  shown.note = sentence;
  draw();
}

// Whether the page can take a folder now.
const free = () => chosen === null && reading === null && shown.view !== "done";

const fileOf = (entry) => new Promise((resolve, reject) => entry.file(resolve, reject));

// Lists a dropped folder. A browser gives the entries in portions, and is asked until none is left. A folder with
// nothing in it is noted by itself, as no file's path names it.
async function walk(folder, prefix, files, paths, folders) {
  const reader = folder.createReader();
  let empty = true;
  while (files.length + folders.length <= LIST_FILES) {
    const entries = await new Promise((resolve, reject) => reader.readEntries(resolve, reject));
    if (entries.length === 0) {
      // The dropped folder itself is not one of them.
      if (empty && prefix) {
        folders.push(prefix.slice(0, -1));
      }
      return;
    }
    empty = false;
    const here = await Promise.all(entries.map((entry) => (entry.isFile ? fileOf(entry) : null)));
    for (let i = 0; i < entries.length; i++) {
      if (here[i]) {
        files.push(here[i]);
        paths.push(prefix + entries[i].name);
      } else {
        await walk(entries[i], `${prefix}${entries[i].name}/`, files, paths, folders);
      }
    }
    reading = files.length;
    draw();
  }
}

async function dropped(entry) {
  reading = 0;
  said = null;
  shown.note = null;
  draw();
  try {
    if (entry.isFile) {
      await takeFile(await fileOf(entry));
    } else {
      const files = [];
      const paths = [];
      const folders = [];
      await walk(entry, "", files, paths, folders);
      await take("folder", entry.name, files, paths, folders);
    }
  } catch {
    refuse(text("unreadable"));
  } finally {
    reading = null;
    draw();
  }
}

function typed() {
  const field = find("digits");
  // A Chinese input method can write full-width digits, and a pasted code can have blanks in it.
  const digits = field.value.normalize("NFKC").replace(/\D/g, "");
  if (field.value !== digits) {
    field.value = digits;
  }
  if (digits.length === 6) {
    give(digits);
  }
}

function give(code) {
  if (code.length === 6 && giveCode) {
    giveCode(code);
    giveCode = null;
  }
}

function listen() {
  find("digits").addEventListener("input", (event) => {
    if (!event.isComposing) {
      typed();
    }
  });
  find("digits").addEventListener("compositionend", typed);
  find("code").addEventListener("submit", (event) => {
    event.preventDefault();
    give(find("digits").value);
  });

  find("other").addEventListener("click", () => {
    letGo(null);
    // Until the phone has answered the list, the name and the numbers are the page's own.
    if (!shown.answer.step) {
      shown.answer = {};
    }
    paint("choose", null);
    wake();
  });
  find("pick-folder").addEventListener("click", () => find("folder").click());
  find("pick-zip").addEventListener("click", () => find("zip").click());
  find("folder").addEventListener("change", (event) => {
    const files = Array.from(event.target.files);
    // Emptied, so that choosing the same folder again is a change again.
    event.target.value = "";
    if (!free()) {
      return;
    }
    const name = files[0]?.webkitRelativePath.split("/")[0] ?? "";
    // The browser names the files of a chosen folder only, so its empty folders stay unknown.
    take("folder", name, files, files.map((file) => file.webkitRelativePath.slice(name.length + 1)), []);
  });
  find("zip").addEventListener("change", (event) => {
    const file = event.target.files[0];
    event.target.value = "";
    if (free() && file) {
      takeFile(file);
    }
  });

  // The whole window takes a drop, or a file that misses the field would take the place of the
  // page.
  const over = (yes) => find("field").classList.toggle("over", yes);
  window.addEventListener("dragover", (event) => {
    event.preventDefault();
    const takes = free() && shown.view === "choose";
    event.dataTransfer.dropEffect = takes ? "copy" : "none";
    over(takes);
  });
  window.addEventListener("dragleave", (event) => {
    if (!event.relatedTarget) {
      over(false);
    }
  });
  window.addEventListener("drop", (event) => {
    event.preventDefault();
    over(false);
    if (!free() || shown.view !== "choose") {
      return;
    }
    // Every entry is taken before the first wait: the browser empties the list once this handler
    // returns.
    const entries = Array.from(event.dataTransfer.items, (item) => item.webkitGetAsEntry()).filter(Boolean);
    if (entries.length > 1) {
      refuse(text("onlyOne"));
    } else if (entries.length === 1) {
      dropped(entries[0]);
    }
  });

  // A page that is loaded again forgets the folder, so the browser asks before it does that.
  window.addEventListener("beforeunload", (event) => {
    if (chosen) {
      event.preventDefault();
      event.returnValue = "";
    }
  });
}

// The page has no word of its own: all come from the phone, in the app's language.
async function loadWords() {
  for (;;) {
    try {
      const response = await fetch("/texts", { cache: "no-store", signal: AbortSignal.timeout(10000) });
      const answer = await response.json();
      if (answer.texts) {
        return answer;
      }
    } catch {
      // The phone is not reached yet. There is no sentence to say so with.
    }
    await sleeps(2000);
  }
}

async function start() {
  const loaded = await loadWords();
  words = loaded.texts;
  document.documentElement.lang = loaded.lang;
  document.title = text("title");
  for (const element of document.querySelectorAll("[data-text]")) {
    element.textContent = text(element.dataset.text);
  }
  listen();
  find("page").hidden = false;

  let answer = await state();
  while (answer !== undefined) {
    answer = await turn(answer);
  }
}

start();
