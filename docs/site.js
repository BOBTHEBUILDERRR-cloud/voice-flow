const $ = s => document.querySelector(s), $$ = s => [...document.querySelectorAll(s)];
const still = matchMedia("(prefers-reduced-motion: reduce)").matches;
const windows = /Win/.test(navigator.platform || navigator.userAgent);
document.documentElement.classList.add("js");

function pressOne(buttons, on) { buttons.forEach(b => b.setAttribute("aria-pressed", b === on)); }

// Put the visitor's own computer first.
$$(".get").forEach(a => a.classList.toggle("other", (a.dataset.os === "windows") !== windows));
if (windows) $(".gets").prepend($(".get[data-os=windows]"));
const setup = $$("[data-setup]");
function showSetup(os) {
  pressOne(setup, setup.find(b => b.dataset.setup === os));
  $$("[data-panel]").forEach(p => p.hidden = p.dataset.panel !== os);
}
setup.forEach(b => b.onclick = () => showSetup(b.dataset.setup));
if (windows) showSetup("windows");

// --- Demo ---
const scenes = {
  dictate: [
    { app: "Mail", said: "um so let's meet on thursday no wait friday at three and can you bring the the notes", out: "Let's meet on Friday at 3. Can you bring the notes?" },
    { app: "Notes", said: "okay for the trip I need first a jacket second uh my charger and third snacks", out: "For the trip I need:\n1. A jacket\n2. My charger\n3. Snacks" },
    { app: "Messages", said: "yeah sounds good uh I'll be there in like ten minutes", out: "Yeah, sounds good, I'll be there in ten minutes" }],
  edit: [
    { app: "Mail", start: "hey can u send me the report asap need it now", said: "make this more polite", out: "Hi, could you send me the report when you get a chance? I need it fairly soon. Thank you!" },
    { app: "Notes", start: "The meeting covered the budget, the new hires, and the move in March.", said: "turn this into a list", out: "The meeting covered:\n- The budget\n- The new hires\n- The move in March" }],
  ask: [
    { app: "Browser", start: "", said: "what's an easy way to remember the planets in order", answer: "Try “My Very Eager Mother Just Served Us Noodles”: Mercury, Venus, Earth, Mars, Jupiter, Saturn, Uranus, Neptune." }],
};
const stage = $(".stage"), pill = $("#pill"), key = $("#key"), text = $("#text"), heard = $("#heard"), status = $("#status"), answer = $("#answer");
const keyNames = { dictate: "", edit: " + Control", ask: " + Shift" };
let mode = "dictate", turn = 0, scene, run = 0, holding = false, touched = false;
const bars = Array.from({ length: 24 }, () => $("#wave").appendChild(document.createElement("i")));
const wait = ms => new Promise(r => setTimeout(r, still ? 0 : ms));

function set(state, label = "") { pill.dataset.state = state; status.textContent = label; if (state !== "listening") heard.textContent = ""; }
function reset() {
  run++; holding = false; key.classList.remove("down");
  const list = scenes[mode];
  scene = list[turn % list.length];
  stage.dataset.mode = mode;
  $("#app").textContent = scene.app;
  text.textContent = "";
  if (mode === "edit") { const m = document.createElement("mark"); m.textContent = scene.start; text.append(m); }
  answer.hidden = true;
  set("idle");
  $("#keyname").textContent = (windows ? "Right Ctrl" : "Right Option") + keyNames[mode];
}
async function down() {
  if (holding) return;
  reset();
  holding = true;
  const mine = run;
  key.classList.add("down");
  $("#hint").textContent = "Now let go.";
  set("listening");
  const words = scene.said.split(" ");
  for (let i = 1; i <= words.length; i++) {
    await wait(110);
    if (run !== mine || !holding) return;
    heard.textContent = words.slice(0, i).join(" ").slice(-90);
  }
}
async function up() {
  if (!holding) return;
  holding = false;
  const mine = run;
  key.classList.remove("down");
  set("thinking", mode === "dictate" ? "Tidying up" : mode === "ask" ? "Thinking" : "Working on it");
  await wait(650);
  if (run !== mine) return;
  $("#hint").textContent = "Press and hold it again.";
  $("#live").textContent = scene.out || scene.answer;
  turn++;
  if (scene.answer) {
    answer.textContent = scene.answer; answer.hidden = false;
    set("talking"); await wait(4200);
    if (run === mine) set("idle");
    return;
  }
  set("idle");
  text.textContent = "";
  scene.out.split(/(\n| )/).forEach((w, i) => {
    if (w === "\n") return text.append(document.createElement("br"));
    const s = document.createElement("span");
    s.className = "in"; s.textContent = w; s.style.animationDelay = i * 14 + "ms"; text.append(s);
  });
}

key.addEventListener("pointerdown", e => { if (e.button) return; touched = true; key.setPointerCapture(e.pointerId); down(); });
for (const e of ["pointerup", "pointercancel", "lostpointercapture"]) key.addEventListener(e, up);
key.addEventListener("contextmenu", e => e.preventDefault());
key.addEventListener("keydown", e => { if ([" ", "Enter"].includes(e.key)) { e.preventDefault(); touched = true; if (!e.repeat) down(); } });
key.addEventListener("keyup", e => { if ([" ", "Enter"].includes(e.key)) up(); });
key.addEventListener("blur", up);
const modes = $$("[data-mode][aria-pressed]");
modes.forEach(b => b.onclick = () => { touched = true; mode = b.dataset.mode; turn = 0; pressOne(modes, b); reset(); $("#hint").textContent = "Press and hold this key."; });
reset();

let visible = false;
function animate(t) {
  if (!visible) return;
  if (["listening", "talking"].includes(pill.dataset.state))
    bars.forEach((b, i) => { const v = Math.abs(Math.sin(t / 170 + i * .75) * Math.sin(t / 410 + i * .31)); b.style.transform = `scaleY(${.14 + v * .86})`; });
  requestAnimationFrame(animate);
}
new IntersectionObserver(([e]) => { const was = visible; visible = e.isIntersecting; if (visible && !was && !still) requestAnimationFrame(animate); }).observe(stage);

// Plays once by itself, so it's clear what the key does.
new IntersectionObserver(async ([e], o) => {
  if (!e.isIntersecting) return;
  o.disconnect();
  await wait(900);
  if (touched) return;
  down();
  await wait(2700);
  if (!touched) up();
}, { threshold: .5 }).observe(stage);

// --- Styles ---
const tones = ["Sounds good, see you there.", "Sounds good, see you there", "sounds good, see you there"], toneButtons = $$("[data-tone]");
toneButtons.forEach(b => b.onclick = () => {
  pressOne(toneButtons, b);
  const me = $("#tone");
  me.textContent = tones[b.dataset.tone];
  me.classList.remove("pop"); void me.offsetWidth; me.classList.add("pop");
});

// --- Things that play when you reach them ---
const seen = new IntersectionObserver(es => es.forEach(e => { if (e.isIntersecting) { seen.unobserve(e.target); setTimeout(() => e.target.classList.add("done"), still ? 0 : 450); } }), { threshold: .35 });
$$(".fix, article, .frames").forEach(e => seen.observe(e));

// --- The ribbon of sound at the top, which leans towards the pointer ---
const mix = ["#8CE5D6", "#A9C9FF", "#CDB2FF", "#FFB7D2", "#FFD0A0"], ribbon = $("#ribbon");
const ribs = Array.from({ length: 45 }, (_, i) => {
  const b = document.createElement("i"), at = i / 44 * (mix.length - 1), n = Math.min(mix.length - 2, Math.floor(at));
  b.style.setProperty("--c", `color-mix(in oklab, ${mix[n + 1]} ${(at - n) * 100}%, ${mix[n]})`);
  b.style.transform = `scaleY(${.12 + .7 * Math.abs(Math.sin(i * .55) * Math.cos(i * .17))})`;
  return ribbon.appendChild(b);
});
let pointer = -1, ribbonOn = false;
addEventListener("pointermove", e => pointer = e.clientX, { passive: true });
function sway(t) {
  if (!ribbonOn) return;
  const box = ribbon.getBoundingClientRect(), left = ribs[0].getBoundingClientRect().left, step = (box.width - 2 * (left - box.left)) / ribs.length;
  ribs.forEach((b, i) => {
    const near = pointer < 0 ? 0 : Math.exp(-(((left + i * step) - pointer) ** 2) / 9000);
    b.style.transform = `scaleY(${Math.min(1, .1 + .62 * (Math.sin(t / 620 + i * .38) * .5 + .5) ** 2 * (.55 + .45 * Math.sin(t / 1300 + i * .17)) + near * .5)})`;
  });
  requestAnimationFrame(sway);
}
if (!still) new IntersectionObserver(([e]) => { const was = ribbonOn; ribbonOn = e.isIntersecting; if (ribbonOn && !was) requestAnimationFrame(sway); }).observe(ribbon);

// --- Pro modes ---
const made = ["Hi Priya,\n\nThe slides are done. I still need your numbers by Wednesday, please.\n\nThanks!", "- [ ] Tell Priya the slides are done\n- [ ] Get Priya's numbers by Wednesday\n- [ ] Book the room", "Dile a Priya que las diapositivas están listas, que todavía necesito sus números para el miércoles, y reserva la sala.", "Goal: write a short message to Priya.\n\nInclude:\n- The slides are finished\n- I need her numbers by Wednesday\n\nThen remind me to book the room."];
const pros = $$("[data-pro]"), became = $("#became");
function showPro(b) { pressOne(pros, b); became.textContent = made[b.dataset.pro]; became.classList.remove("pop"); void became.offsetWidth; became.classList.add("pop"); }
pros.forEach(b => b.onclick = () => showPro(b));
became.textContent = made[0];
