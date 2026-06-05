const state = {
  covers: [],
  coverIndex: 0,
  note: null,
  stream: null,
  capturedPhoto: null,
  result: null,
  inputLocked: false,
};

const $ = (selector) => document.querySelector(selector);
const screens = [...document.querySelectorAll(".screen")];

function showToast(message, timeout = 3600) {
  const toast = $("#toast");
  toast.textContent = message;
  toast.classList.remove("hidden");
  window.clearTimeout(showToast.timer);
  showToast.timer = window.setTimeout(() => toast.classList.add("hidden"), timeout);
}

function showScreen(name) {
  screens.forEach((screen) => screen.classList.toggle("active", screen.dataset.screen === name));
  state.inputLocked = true;
  window.setTimeout(() => { state.inputLocked = false; }, 560);
  if (name !== "camera") stopCamera();
  if (name === "home") resetCameraPreview();
}

function cover() { return state.covers[state.coverIndex]; }
function renderCover() {
  if (!cover()) return;
  const image = $("#cover-image");
  image.style.opacity = "0";
  window.setTimeout(() => {
    image.src = `/ui/Covers/${encodeURIComponent(cover().file)}`;
    image.alt = cover().name;
    image.style.opacity = "1";
  }, 120);
}

async function startCamera() {
  if (state.stream) return;
  try {
    state.stream = await navigator.mediaDevices.getUserMedia({
      video: { width: { ideal: 1920 }, height: { ideal: 1080 }, facingMode: "user" },
      audio: false,
    });
    $("#camera-video").srcObject = state.stream;
    $("#camera-placeholder").classList.add("hidden");
  } catch (error) {
    showToast("无法打开摄像头，请允许浏览器使用摄像头并检查设备连接。", 6000);
  }
}

function stopCamera() {
  if (!state.stream) return;
  state.stream.getTracks().forEach((track) => track.stop());
  state.stream = null;
}

function resetCameraPreview() {
  state.capturedPhoto = null;
  $("#camera-video").style.display = "block";
  $("#camera-canvas").style.display = "none";
  $("#camera-submit").classList.add("hidden");
  $("#camera-primary").classList.remove("hidden");
  $("#camera-primary").dataset.action = "start-capture";
  $("#camera-primary img").src = "/ui/04拍照/开始拍照.png";
  $("#camera-title").textContent = "按下开始拍照后开始倒计时，您有5秒的准备时间";
}

async function captureWithCountdown() {
  await startCamera();
  if (!state.stream) return;
  const countdown = $("#countdown");
  for (let value = 5; value > 0; value -= 1) {
    countdown.textContent = value;
    await new Promise((resolve) => setTimeout(resolve, 1000));
  }
  countdown.textContent = "";
  captureFrame();
}

function captureFrame() {
  const video = $("#camera-video");
  const canvas = $("#camera-canvas");
  canvas.width = video.videoWidth || 1920;
  canvas.height = video.videoHeight || 1080;
  const ctx = canvas.getContext("2d");
  ctx.translate(canvas.width, 0);
  ctx.scale(-1, 1);
  ctx.drawImage(video, 0, 0, canvas.width, canvas.height);
  state.capturedPhoto = canvas.toDataURL("image/jpeg", 0.94);
  video.style.display = "none";
  canvas.style.display = "block";
  $("#camera-title").textContent = "您已完成留影";
  $("#camera-primary img").src = "/ui/04拍照/重新拍照.png";
  $("#camera-primary").dataset.action = "retake";
  $("#camera-submit").classList.remove("hidden");
}

async function submitPhoto() {
  if (!state.capturedPhoto) return showToast("请先拍摄照片");
  showScreen("processing");
  try {
    const response = await fetch("/api/process", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ cover: cover().file, photo: state.capturedPhoto, note: state.note }),
    });
    const data = await response.json();
    if (!response.ok || !data.ok) throw new Error(data.error || "照片处理失败");
    state.result = data;
    $("#result-image").src = data.result;
    $("#qr-image").src = data.qr;
    showScreen("result");
  } catch (error) {
    showScreen("camera");
    await startCamera();
    showToast(error.message, 7200);
  }
}

const noteCanvas = $("#note-canvas");
const noteCtx = noteCanvas.getContext("2d");
let drawing = false;
function notePoint(event) {
  const rect = noteCanvas.getBoundingClientRect();
  const pointer = event.touches?.[0] || event;
  return {
    x: (pointer.clientX - rect.left) * (noteCanvas.width / rect.width),
    y: (pointer.clientY - rect.top) * (noteCanvas.height / rect.height),
  };
}
function beginNote(event) {
  drawing = true;
  const point = notePoint(event);
  noteCtx.beginPath();
  noteCtx.moveTo(point.x, point.y);
  event.preventDefault();
}
function drawNote(event) {
  if (!drawing) return;
  const point = notePoint(event);
  noteCtx.lineWidth = 10;
  noteCtx.lineCap = "round";
  noteCtx.lineJoin = "round";
  noteCtx.strokeStyle = "#8e473b";
  noteCtx.lineTo(point.x, point.y);
  noteCtx.stroke();
  event.preventDefault();
}
function endNote() { drawing = false; }
["mousedown", "touchstart"].forEach((event) => noteCanvas.addEventListener(event, beginNote, { passive: false }));
["mousemove", "touchmove"].forEach((event) => noteCanvas.addEventListener(event, drawNote, { passive: false }));
["mouseup", "mouseleave", "touchend"].forEach((event) => noteCanvas.addEventListener(event, endNote));

async function handleAction(action) {
  if (action === "goto-home") { showScreen("home"); return; }
  if (action === "goto-select") { showScreen("select"); return; }
  if (action === "previous-cover" || action === "next-cover") {
    const offset = action === "next-cover" ? 1 : -1;
    state.coverIndex = (state.coverIndex + offset + state.covers.length) % state.covers.length;
    renderCover(); return;
  }
  if (action === "open-note") { $("#note-modal").classList.remove("hidden"); return; }
  if (action === "close-note") { $("#note-modal").classList.add("hidden"); return; }
  if (action === "clear-note") { noteCtx.clearRect(0, 0, noteCanvas.width, noteCanvas.height); state.note = null; return; }
  if (action === "save-note") { state.note = noteCanvas.toDataURL("image/png"); $("#note-modal").classList.add("hidden"); showToast("留言已保存"); return; }
  if (action === "goto-camera") { resetCameraPreview(); showScreen("camera"); await startCamera(); return; }
  if (action === "start-capture") { await captureWithCountdown(); return; }
  if (action === "retake") { resetCameraPreview(); await startCamera(); await captureWithCountdown(); return; }
  if (action === "submit-photo") { await submitPhoto(); return; }
  if (action === "goto-qr") { showScreen("qr"); return; }
  if (action === "restart") { resetCameraPreview(); state.note = null; noteCtx.clearRect(0, 0, noteCanvas.width, noteCanvas.height); showScreen("select"); }
}

document.addEventListener("click", (event) => {
  const button = event.target.closest("[data-action]");
  if (!button || state.inputLocked) return;
  button.classList.add("button-pop");
  window.setTimeout(() => button.classList.remove("button-pop"), 220);
  handleAction(button.dataset.action);
});

fetch("/api/config")
  .then((response) => response.json())
  .then((config) => { state.covers = config.covers; renderCover(); })
  .catch(() => showToast("背景素材加载失败，请检查服务是否正常启动。"));

document.addEventListener("keydown", (event) => {
  if (event.key !== "Escape") return;
  if (window.pywebview?.api?.close_app) window.pywebview.api.close_app();
});
