using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Networking;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>
/// 时光印记 —— 人脸抠图留影亭。
/// 完全复刻 ET 项目效果，自带抠图服务自动管理。
/// 启动时自动拉起抠图引擎，退出时自动关闭。
/// 无需安装 Python，无需外部依赖。
/// </summary>
public class PhotoBoothApp : MonoBehaviour
{
    private const float DesignWidth = 3840f;
    private const float DesignHeight = 2160f;
    private const string PhotoKioskBaseUrl = "http://127.0.0.1:8765";

    private static string ServerRoot
    {
        get
        {
            string bundled = Path.Combine(Application.streamingAssetsPath, "PhotoKiosk");
            if (Directory.Exists(bundled) && File.Exists(Path.Combine(bundled, "时光印记.exe")))
                return bundled;
            string dev = @"E:\AI_Projects\Demo\photo_kiosk\dist\时光印记";
            if (Directory.Exists(dev)) return dev;
            string src = @"E:\AI_Projects\Demo\photo_kiosk";
            if (Directory.Exists(src)) return src;
            return bundled;
        }
    }

    private static string ServerExe
    {
        get
        {
            string exe = Path.Combine(ServerRoot, "时光印记.exe");
            if (File.Exists(exe)) return exe;
            return "";
        }
    }

    private RectTransform _root;
    private Font _displayFont;
    private string _selectedCoverName = "兴国寺";
    private readonly string _message = "博兴县兴国寺真棒!";
    private int _countdownVersion;
    private bool _hasDrawingMessage;
    private bool _isDrawing;
    private Vector2 _lastDrawPoint;
    private readonly List<GameObject> _screenObjects = new();
    private readonly List<string> _coverNames = new() { "兴国寺", "董永公园", "董永祠", "麻大湖" };

    private RawImage _standbyVideo;
    private VideoPlayer _standbyPlayer;
    private RenderTexture _standbyTexture;
    private Text _countdownText;
    private RawImage _messageCanvas;
    private RectTransform _messageCanvasRect;
    private Text _drawHint;
    private Texture2D _messageTexture;
    private WebCamTexture _cameraTexture;
    private RawImage _cameraPreview;
    private Texture2D _capturedPhoto;
    private Texture2D _compositedPhoto;
    private Texture2D _resultQr;
    private string _shareUrl;
    private string _processError;
    private bool _isDestroyed;
    private Process _serverProcess;

    private static Color Ink() => new(0.58f, 0.22f, 0.18f, 1f);
    private static Color DarkInk() => new(0.38f, 0.12f, 0.1f, 1f);

    // ═══ Auto-create Canvas + EventSystem ═══

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoCreate()
    {
        if (FindFirstObjectByType<PhotoBoothApp>() != null) return;
        if (FindFirstObjectByType<EventSystem>() == null)
        {
            GameObject esGo = new("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            DontDestroyOnLoad(esGo);
        }
        GameObject canvasGo = new("PhotoBoothCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(DesignWidth, DesignHeight);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        canvasGo.AddComponent<PhotoBoothApp>();
    }

    // ═══ Lifecycle ═══

    private void Awake()
    {
        _root = GetComponent<RectTransform>();
        _root.anchorMin = Vector2.zero;
        _root.anchorMax = Vector2.one;
        _root.offsetMin = Vector2.zero;
        _root.offsetMax = Vector2.zero;

        _displayFont = Resources.Load<Font>("PhotoBooth/02选择背景/香蕉涂宋灵感体") ??
                       Resources.GetBuiltinResource<Font>("Arial.ttf");

        AddCommonBackground();
        AddText("LoadingTitle", "时光印记", 120, new Vector2(0f, 200f), new Vector2(1600f, 200f));
        AddText("LoadingTip", "正在启动抠图引擎...", 52, Vector2.zero, new Vector2(1200f, 120f));
        StartCoroutine(StartServerThenShowStandby());
    }

    private void OnDestroy()
    {
        _isDestroyed = true;
        ClearScreen();
        KillServerProcess();
    }

    private void OnApplicationQuit()
    {
        KillServerProcess();
    }

    // ═══════════════════════════════════════════
    //  Server Lifecycle
    // ═══════════════════════════════════════════

    private IEnumerator StartServerThenShowStandby()
    {
        yield return StartCoroutine(EnsureKioskServerReady());
        ClearScreen();
        if (!string.IsNullOrEmpty(_processError))
            ShowStandbyWithError();
        else
            ShowStandby();
    }

    private void ShowStandbyWithError()
    {
        ++_countdownVersion;
        AddCommonBackground();
        AddText("StandbyMainTitle", "时光印记", 190, new Vector2(0f, 315f), new Vector2(1600f, 240f));
        AddText("StandbySubTitle", "博兴县博物馆打卡留影", 72, new Vector2(0f, 120f), new Vector2(1500f, 120f));
        AddText("ServerError", _processError, 42, new Vector2(0f, -200f), new Vector2(2000f, 200f),
            TextAnchor.MiddleCenter, new Color(0.8f, 0.2f, 0.1f, 1f));
        AddButton("RetryServer", "PhotoBooth/01待机页/去留影", new Vector2(0f, -560f), new Vector2(532f, 174f),
            () => StartCoroutine(RetryServer()));
    }

    private IEnumerator RetryServer()
    {
        ClearScreen();
        AddCommonBackground();
        AddText("RetryTitle", "时光印记", 120, new Vector2(0f, 200f), new Vector2(1600f, 200f));
        AddText("RetryTip", "正在重新启动抠图引擎...", 52, Vector2.zero, new Vector2(1200f, 120f));
        yield return StartCoroutine(StartServerThenShowStandby());
    }

    private void KillServerProcess()
    {
        if (_serverProcess != null && !_serverProcess.HasExited)
        {
            try { _serverProcess.Kill(); _serverProcess.WaitForExit(3000); } catch { }
            _serverProcess.Dispose();
            _serverProcess = null;
        }
    }

    // ═══════════════════════════════════════════
    //  Screen / UI Helpers
    // ═══════════════════════════════════════════

    private void ClearScreen()
    {
        foreach (GameObject go in _screenObjects) { if (go != null) Destroy(go); }
        _screenObjects.Clear();
        _countdownText = null; _messageCanvas = null; _messageCanvasRect = null;
        _drawHint = null; _processError = "";
        ReleaseVideo();
    }

    private void ReleaseVideo()
    {
        if (_standbyPlayer != null) { _standbyPlayer.Stop(); Destroy(_standbyPlayer); _standbyPlayer = null; }
        if (_standbyTexture != null) { _standbyTexture.Release(); Destroy(_standbyTexture); _standbyTexture = null; }
        _standbyVideo = null;
    }

    private void StopCamera()
    {
        if (_cameraTexture != null && _cameraTexture.isPlaying) _cameraTexture.Stop();
        _cameraPreview = null;
    }

    private GameObject AddScreenObject(GameObject go) { _screenObjects.Add(go); return go; }

    private RectTransform Rect(string name, Transform parent = null)
    {
        GameObject go = new(name, typeof(RectTransform));
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent ?? _root, false);
        return (RectTransform)AddScreenObject(go).transform;
    }

    private static void SetRect(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private static Sprite LoadSprite(string path)
    {
        Texture2D tex = Resources.Load<Texture2D>(path);
        if (tex == null) return null;
        return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
    }

    private Image AddImage(string name, string path, Vector2 pos, Vector2 size, Transform parent = null)
    {
        RectTransform rect = Rect(name, parent); SetRect(rect, pos, size);
        Image img = rect.gameObject.AddComponent<Image>();
        img.sprite = LoadSprite(path);
        img.preserveAspect = false;
        return img;
    }

    private RawImage AddRaw(string name, Texture texture, Vector2 position, Vector2 size)
    {
        RectTransform rect = Rect(name); SetRect(rect, position, size);
        RawImage raw = rect.gameObject.AddComponent<RawImage>();
        raw.texture = texture;
        return raw;
    }

    private RawImage AddRaw(string name, Texture texture, Vector2 position, Vector2 size, Transform parent)
    {
        RectTransform rect = Rect(name, parent); SetRect(rect, position, size);
        RawImage raw = rect.gameObject.AddComponent<RawImage>();
        raw.texture = texture;
        return raw;
    }

    private Text AddText(string name, string content, int fontSize, Vector2 position, Vector2 size,
        TextAnchor anchor = TextAnchor.MiddleCenter, Color? color = null, Transform parent = null)
    {
        RectTransform rect = Rect(name, parent); SetRect(rect, position, size);
        Text text = rect.gameObject.AddComponent<Text>();
        text.text = content; text.font = _displayFont; text.fontSize = fontSize;
        text.alignment = anchor; text.color = color ?? Ink();
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        Shadow shadow = rect.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0.95f, 0.82f, 0.65f, 0.35f);
        shadow.effectDistance = new Vector2(2f, -2f);
        return text;
    }

    private Button AddButton(string name, string spritePath, Vector2 position, Vector2 size, Action onClick)
    {
        Image img = AddImage(name, spritePath, position, size);
        Button btn = img.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(() => onClick());
        return btn;
    }

    private void AddCommonBackground(string path = "PhotoBooth/02选择背景/BJ")
    {
        AddImage("Background", path, Vector2.zero, new Vector2(DesignWidth, DesignHeight));
    }

    private void AddTitle(string title, int size = 92)
    {
        AddText("Title", title, size, new Vector2(0f, 940f), new Vector2(2200f, 140f));
    }

    private void AddBottomNav(string leftImage, Action leftAction, string rightImage, Action rightAction)
    {
        AddButton("LeftNav", leftImage, new Vector2(-1200f, -950f), new Vector2(400f, 160f), leftAction);
        AddButton("RightNav", rightImage, new Vector2(1200f, -950f), new Vector2(400f, 160f), rightAction);
    }

    // ═══════════════════════════════════════════
    //  Page 1: Standby
    // ═══════════════════════════════════════════

    private void ShowStandby()
    {
        ++_countdownVersion;
        ClearScreen();
        StopCamera();

        VideoClip clip = Resources.Load<VideoClip>("PhotoBooth/待机页背景");
        if (clip != null)
        {
            _standbyTexture = new RenderTexture((int)DesignWidth, (int)DesignHeight, 0);
            _standbyVideo = AddRaw("StandbyVideo", _standbyTexture, Vector2.zero, new Vector2(DesignWidth, DesignHeight));
            _standbyPlayer = _root.gameObject.AddComponent<VideoPlayer>();
            _standbyPlayer.clip = clip;
            _standbyPlayer.renderMode = VideoRenderMode.RenderTexture;
            _standbyPlayer.targetTexture = _standbyTexture;
            _standbyPlayer.isLooping = true;
            _standbyPlayer.Play();
        }
        else
        {
            AddCommonBackground();
        }

        AddText("StandbyMainTitle", "时光印记", 190, new Vector2(0f, 315f), new Vector2(1600f, 240f));
        AddText("StandbySubTitle", "博兴县博物馆打卡留影", 72, new Vector2(0f, 120f), new Vector2(1500f, 120f));
        AddButton("GoPhoto", "PhotoBooth/01待机页/去留影", new Vector2(0f, -560f), new Vector2(532f, 174f), ShowSelectBackground);
    }

    // ═══════════════════════════════════════════
    //  Page 2: Select Background
    // ═══════════════════════════════════════════

    private void ShowSelectBackground()
    {
        ++_countdownVersion;
        ClearScreen();
        StopCamera();
        AddCommonBackground();
        AddTitle("选择您想要的留影背景");
        AddShowcase("点击此处留言", true);
        AddButton("Prev", "PhotoBooth/02选择背景/上一页", new Vector2(-1445f, 0f), new Vector2(157f, 88f), PreviousCover);
        AddButton("Next", "PhotoBooth/02选择背景/下一页", new Vector2(1445f, 0f), new Vector2(157f, 88f), NextCover);
        AddBottomNav("PhotoBooth/02选择背景/返回", ShowStandby, "PhotoBooth/02选择背景/下一步", ShowPhotoReady);
    }

    private void AddShowcase(string bottomText, bool canMessage)
    {
        AddImage("Frame", "PhotoBooth/02选择背景/相框", new Vector2(0f, 60f), new Vector2(2000f, 1544f));
        AddImage("Cover", "PhotoBooth/Covers/" + _selectedCoverName, new Vector2(0f, 110f), new Vector2(1794f, 1271f));
        AddImage("TitleSticker", "PhotoBooth/02选择背景/标题贴纸", new Vector2(0f, 725f), new Vector2(389f, 158f));
        AddText("StickerText", _selectedCoverName, 60, new Vector2(0f, 728f), new Vector2(330f, 92f));

        Text bottom = AddText("BottomMessage",
            _hasDrawingMessage ? "" : bottomText, 70,
            new Vector2(0f, -625f), new Vector2(1260f, 115f));

        if (_hasDrawingMessage && _messageTexture != null)
        {
            RawImage drawing = AddRaw("BottomDrawing", _messageTexture, new Vector2(0f, -625f), new Vector2(850f, 175f));
            drawing.raycastTarget = false;
        }

        if (canMessage)
        {
            Button button = bottom.gameObject.AddComponent<Button>();
            button.onClick.AddListener(ShowMessagePopup);
            bottom.raycastTarget = true;
        }
    }

    private void PreviousCover()
    {
        int index = _coverNames.IndexOf(_selectedCoverName);
        _selectedCoverName = _coverNames[(index + _coverNames.Count - 1) % _coverNames.Count];
        ShowSelectBackground();
    }

    private void NextCover()
    {
        int index = _coverNames.IndexOf(_selectedCoverName);
        _selectedCoverName = _coverNames[(index + 1) % _coverNames.Count];
        ShowSelectBackground();
    }

    // ═══════════════════════════════════════════
    //  Message Popup (overlay)
    // ═══════════════════════════════════════════

    private void ShowMessagePopup()
    {
        AddImage("PopupShade", "PhotoBooth/03留言弹窗/半透明遮罩", Vector2.zero, new Vector2(DesignWidth, DesignHeight));
        AddImage("PopupBg", "PhotoBooth/03留言弹窗/弹窗背景", new Vector2(0f, 45f), new Vector2(2046f, 802f));
        AddButton("PopupClose", "PhotoBooth/03留言弹窗/叉", new Vector2(990f, 425f), new Vector2(91f, 91f), ShowSelectBackground);
        AddText("PopupTitle", "用一句话说出你的心声", 60, new Vector2(0f, 398f), new Vector2(1000f, 110f));
        AddImage("InputMask", "PhotoBooth/03留言弹窗/Mask", new Vector2(0f, 105f), new Vector2(1803f, 376f));

        if (_messageTexture == null) CreateMessageTexture();

        RectTransform drawRect = Rect("MessageDrawArea");
        SetRect(drawRect, new Vector2(0f, 105f), new Vector2(1700f, 300f));
        RawImage drawImage = drawRect.gameObject.AddComponent<RawImage>();
        drawImage.texture = _messageTexture;
        drawImage.raycastTarget = true;
        AddScreenObject(drawImage.gameObject);
        _messageCanvas = drawImage;
        _messageCanvasRect = drawRect;
        AddDrawEvents(drawImage.gameObject);

        AddButton("PopupRewrite", "PhotoBooth/03留言弹窗/重写", new Vector2(-240f, -340f), new Vector2(257f, 92f),
            () => { ClearMessageTexture(); drawImage.texture = _messageTexture; });
        AddButton("PopupSubmit", "PhotoBooth/03留言弹窗/提交", new Vector2(240f, -340f), new Vector2(257f, 92f),
            ShowSelectBackground);
    }

    // ═══════════════════════════════════════════
    //  Page 3: Photo Ready
    // ═══════════════════════════════════════════

    private void ShowPhotoReady()
    {
        ++_countdownVersion;
        ClearScreen();
        AddCommonBackground("PhotoBooth/04拍照/BJ");
        AddTitle("按下开始拍照后开始倒计时，您有5秒的准备时间", 82);
        AddCameraPreview(new Vector2(0f, 45f), new Vector2(1700f, 960f));
        AddBottomNav("PhotoBooth/04拍照/返回", ShowSelectBackground,
            "PhotoBooth/04拍照/开始拍照", () => StartCoroutine(StartCountdown()));
    }

    // ═══════════════════════════════════════════
    //  Countdown + Capture + Process
    // ═══════════════════════════════════════════

    private IEnumerator StartCountdown()
    {
        ++_countdownVersion;
        int version = _countdownVersion;

        _countdownText = AddText("Countdown", "5", 520, new Vector2(0f, 180f), new Vector2(900f, 650f));

        for (int number = 5; number >= 1; --number)
        {
            if (version != _countdownVersion || _isDestroyed || _countdownText == null) yield break;
            _countdownText.text = number.ToString();
            yield return new WaitForSeconds(1f);
        }

        if (version != _countdownVersion || _isDestroyed) yield break;

        CapturePhoto();
        yield return StartCoroutine(ProcessCapturedPhoto());
        ShowPhotoDone();
    }

    private IEnumerator ProcessCapturedPhoto()
    {
        _compositedPhoto = null; _resultQr = null; _shareUrl = ""; _processError = "";

        if (_capturedPhoto == null)
        {
            _processError = "没有可处理的拍照画面";
            yield break;
        }

        ClearScreen();
        AddCommonBackground();
        AddTitle("正在生成留影照片", 92);
        AddText("ProcessingTip", "正在进行人像抠图与背景合成，请稍候", 58, Vector2.zero, new Vector2(1600f, 140f));

        yield return StartCoroutine(EnsureKioskServerReady());
        if (!string.IsNullOrEmpty(_processError)) yield break;

        string photoData = "data:image/jpeg;base64," + Convert.ToBase64String(_capturedPhoto.EncodeToJPG(94));
        string noteData = "";
        if (_hasDrawingMessage && _messageTexture != null)
            noteData = "data:image/png;base64," + Convert.ToBase64String(_messageTexture.EncodeToPNG());

        string json = "{" +
            "\"cover\":\"" + EscapeJson(_selectedCoverName + ".png") + "\"," +
            "\"photo\":\"" + photoData + "\"," +
            "\"note\":" + (string.IsNullOrEmpty(noteData) ? "null" : "\"" + noteData + "\"") + "}";

        using UnityWebRequest request = new(PhotoKioskBaseUrl + "/api/process", "POST");
        byte[] body = Encoding.UTF8.GetBytes(json);
        request.uploadHandler = new UploadHandlerRaw(body);
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            _processError = "抠图合成失败: " + request.error;
            yield break;
        }

        string response = request.downloadHandler.text;
        if (!response.Contains("\"ok\": true") && !response.Contains("\"ok\":true"))
        {
            _processError = ExtractJsonString(response, "error");
            if (string.IsNullOrWhiteSpace(_processError)) _processError = "抠图服务返回异常";
            yield break;
        }

        string resultPath = ExtractJsonString(response, "result");
        string qrPath = ExtractJsonString(response, "qr");
        _shareUrl = ExtractJsonString(response, "share_url");

        yield return StartCoroutine(DownloadTexture(ToAbsoluteUrl(resultPath), tex => _compositedPhoto = tex));
        yield return StartCoroutine(DownloadTexture(ToAbsoluteUrl(qrPath), tex => _resultQr = tex));
    }

    // ═══════════════════════════════════════════
    //  Page 4: Photo Done
    // ═══════════════════════════════════════════

    private void ShowPhotoDone()
    {
        ClearScreen();
        AddCommonBackground();
        AddTitle("您已完成留影");
        AddPhotoResult();
        AddBottomNav("PhotoBooth/05扫码带走/重新留影", ShowSelectBackground,
            "PhotoBooth/05扫码带走/扫码带走", ShowQr);
    }

    private void AddPhotoResult()
    {
        AddImage("Frame", "PhotoBooth/02选择背景/相框", new Vector2(0f, 60f), new Vector2(2000f, 1544f));

        Texture photo = _compositedPhoto != null ? _compositedPhoto :
            _capturedPhoto != null ? _capturedPhoto : (Texture)_cameraTexture;

        if (photo != null)
            AddRaw("CapturedPhoto", photo, new Vector2(0f, 110f), new Vector2(1794f, 1271f));
        else
            AddImage("Cover", "PhotoBooth/Covers/" + _selectedCoverName, new Vector2(0f, 110f), new Vector2(1794f, 1271f));

        AddImage("TitleSticker", "PhotoBooth/02选择背景/标题贴纸", new Vector2(0f, 725f), new Vector2(389f, 158f));
        AddText("StickerText", _selectedCoverName, 60, new Vector2(0f, 728f), new Vector2(330f, 92f));

        if (_compositedPhoto == null && _hasDrawingMessage && _messageTexture != null)
            AddRaw("ResultDrawing", _messageTexture, new Vector2(0f, -625f), new Vector2(850f, 175f));
        else if (_compositedPhoto == null)
            AddText("ResultDefaultMessage", _message, 70, new Vector2(0f, -625f), new Vector2(1260f, 115f));

        if (!string.IsNullOrWhiteSpace(_processError))
            AddText("ProcessError", _processError, 34, new Vector2(0f, -760f), new Vector2(1600f, 80f));
    }

    // ═══════════════════════════════════════════
    //  Page 5: QR Code
    // ═══════════════════════════════════════════

    private void ShowQr()
    {
        ClearScreen();
        AddCommonBackground();
        AddTitle("请扫码带走您的照片", 92);

        if (_resultQr != null)
            AddRaw("QrCode", _resultQr, new Vector2(0f, 80f), new Vector2(720f, 720f));
        else
            AddImage("QrCode", "PhotoBooth/Generated/TakeAwayQr", new Vector2(0f, 80f), new Vector2(720f, 720f));

        AddBottomNav("PhotoBooth/05扫码带走/返回首页", ShowStandby,
            "PhotoBooth/05扫码带走/重新留影", ShowSelectBackground);
    }

    // ═══════════════════════════════════════════
    //  Drawing
    // ═══════════════════════════════════════════

    private void CreateMessageTexture()
    {
        _messageTexture = new Texture2D(1024, 256, TextureFormat.RGBA32, false);
        ClearMessageTexture();
    }

    private void ClearMessageTexture()
    {
        if (_messageTexture == null) return;
        Color[] pixels = new Color[_messageTexture.width * _messageTexture.height];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color(1f, 1f, 1f, 0f);
        _messageTexture.SetPixels(pixels); _messageTexture.Apply();
        _hasDrawingMessage = false; _isDrawing = false;
    }

    private void AddDrawEvents(GameObject target)
    {
        EventTrigger trigger = target.AddComponent<EventTrigger>();
        AddEvent(trigger, EventTriggerType.PointerDown, data => BeginDraw((PointerEventData)data));
        AddEvent(trigger, EventTriggerType.Drag, data => OnDraw((PointerEventData)data));
        AddEvent(trigger, EventTriggerType.PointerUp, _ => _isDrawing = false);
    }

    private static void AddEvent(EventTrigger trigger, EventTriggerType type, Action<BaseEventData> action)
    {
        EventTrigger.Entry entry = new() { eventID = type };
        entry.callback.AddListener(data => action(data));
        trigger.triggers.Add(entry);
    }

    private void BeginDraw(PointerEventData data)
    {
        if (TryGetDrawPoint(data, out Vector2 p))
        {
            _isDrawing = true; _lastDrawPoint = p;
            PaintCircle(p, 9); _messageTexture.Apply();
            _hasDrawingMessage = true;
        }
    }

    private void OnDraw(PointerEventData data)
    {
        if (!_isDrawing || !TryGetDrawPoint(data, out Vector2 p)) return;
        PaintLine(_lastDrawPoint, p, 9); _lastDrawPoint = p;
        _messageTexture.Apply(); _hasDrawingMessage = true;
    }

    private bool TryGetDrawPoint(PointerEventData data, out Vector2 point)
    {
        point = Vector2.zero;
        if (_messageCanvasRect == null || _messageTexture == null) return false;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _messageCanvasRect, data.position, data.pressEventCamera, out Vector2 local))
            return false;
        Rect r = _messageCanvasRect.rect;
        point = new Vector2(
            Mathf.InverseLerp(r.xMin, r.xMax, local.x) * _messageTexture.width,
            Mathf.InverseLerp(r.yMin, r.yMax, local.y) * _messageTexture.height);
        return point.x >= 0 && point.x < _messageTexture.width && point.y >= 0 && point.y < _messageTexture.height;
    }

    private void PaintLine(Vector2 from, Vector2 to, int radius)
    {
        float dist = Vector2.Distance(from, to);
        int steps = Mathf.Max(1, Mathf.CeilToInt(dist / 4f));
        for (int i = 0; i <= steps; i++)
            PaintCircle(Vector2.Lerp(from, to, i / (float)steps), radius);
    }

    private void PaintCircle(Vector2 center, int radius)
    {
        Color c = DarkInk();
        int minX = Mathf.Max(0, Mathf.RoundToInt(center.x) - radius);
        int maxX = Mathf.Min(_messageTexture.width - 1, Mathf.RoundToInt(center.x) + radius);
        int minY = Mathf.Max(0, Mathf.RoundToInt(center.y) - radius);
        int maxY = Mathf.Min(_messageTexture.height - 1, Mathf.RoundToInt(center.y) + radius);
        for (int y = minY; y <= maxY; y++)
            for (int x = minX; x <= maxX; x++)
                if ((new Vector2(x, y) - center).sqrMagnitude <= radius * radius)
                    _messageTexture.SetPixel(x, y, c);
    }

    // ═══════════════════════════════════════════
    //  Camera
    // ═══════════════════════════════════════════

    private void EnsureCamera()
    {
        if (_cameraTexture == null)
        {
            if (WebCamTexture.devices.Length <= 0) return;
            _cameraTexture = new WebCamTexture(WebCamTexture.devices[0].name, 1920, 1080, 30);
        }
        if (!_cameraTexture.isPlaying) _cameraTexture.Play();
    }

    private void AddCameraPreview(Vector2 position, Vector2 size)
    {
        EnsureCamera();
        if (_cameraTexture != null)
        {
            _cameraPreview = AddRaw("CameraPreview", _cameraTexture, position, size);
            _cameraPreview.color = Color.white;
            return;
        }
        AddImage("CameraFallback", "PhotoBooth/02选择背景/镂空背景", position, size);
        AddText("CameraFallbackText", "未检测到摄像头画面", 70, position, new Vector2(900f, 120f));
    }

    private void CapturePhoto()
    {
        if (_cameraTexture == null || _cameraTexture.width <= 16 || _cameraTexture.height <= 16) return;
        _capturedPhoto = new Texture2D(_cameraTexture.width, _cameraTexture.height, TextureFormat.RGBA32, false);
        _capturedPhoto.SetPixels32(_cameraTexture.GetPixels32());
        _capturedPhoto.Apply();
    }

    // ═══════════════════════════════════════════
    //  Kiosk Server
    // ═══════════════════════════════════════════

    private IEnumerator EnsureKioskServerReady()
    {
        bool healthy = false;
        yield return StartCoroutine(CheckKioskHealth(h => healthy = h));
        if (healthy) yield break;

        StartKioskServer();
        for (int i = 0; i < 20; i++)
        {
            yield return new WaitForSeconds(0.5f);
            yield return StartCoroutine(CheckKioskHealth(h => healthy = h));
            if (healthy) yield break;
        }
        _processError = "抠图引擎启动超时，请检查服务是否正常。";
    }

    private IEnumerator CheckKioskHealth(Action<bool> callback)
    {
        using UnityWebRequest request = UnityWebRequest.Get(PhotoKioskBaseUrl + "/health");
        request.timeout = 2;
        yield return request.SendWebRequest();
        bool ok = request.result == UnityWebRequest.Result.Success &&
                  request.downloadHandler.text.Contains("\"status\"") &&
                  request.downloadHandler.text.Contains("\"ok\"");
        callback(ok);
    }

    private void StartKioskServer()
    {
        try
        {
            KillServerProcess();

            string exePath = ServerExe;
            string workDir = ServerRoot;

            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
            {
                // Fallback: try start.bat
                string batPath = Path.Combine(workDir, "start.bat");
                if (File.Exists(batPath))
                {
                    ProcessStartInfo psi = new()
                    {
                        FileName = "cmd.exe",
                        Arguments = "/c start \"photo-kiosk\" /min \"" + batPath + "\"",
                        WorkingDirectory = workDir,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                    };
                    psi.EnvironmentVariables["KIOSK_OPEN_BROWSER"] = "0";
                    _serverProcess = Process.Start(psi);
                    UnityEngine.Debug.Log("[PhotoBooth] Server started via batch: " + batPath);
                    return;
                }
                _processError = "抠图服务未找到，请确保 PhotoKiosk 目录存在。";
                UnityEngine.Debug.LogError("[PhotoBooth] " + _processError);
                return;
            }

            ProcessStartInfo startInfo = new()
            {
                FileName = exePath,
                WorkingDirectory = workDir,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            startInfo.EnvironmentVariables["KIOSK_OPEN_BROWSER"] = "0";
            startInfo.EnvironmentVariables["PORT"] = "8765";
            _serverProcess = Process.Start(startInfo);
            UnityEngine.Debug.Log("[PhotoBooth] Server process started: " + exePath);
        }
        catch (Exception e)
        {
            _processError = "启动抠图引擎失败: " + e.Message;
            UnityEngine.Debug.LogError("[PhotoBooth] " + _processError);
        }
    }

    private IEnumerator DownloadTexture(string url, Action<Texture2D> callback)
    {
        if (string.IsNullOrWhiteSpace(url)) { callback(null); yield break; }
        using UnityWebRequest request = UnityWebRequestTexture.GetTexture(url);
        yield return request.SendWebRequest();
        callback(request.result == UnityWebRequest.Result.Success
            ? DownloadHandlerTexture.GetContent(request) : null);
    }

    // ═══════════════════════════════════════════
    //  Utilities
    // ═══════════════════════════════════════════

    private static string ToAbsoluteUrl(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        if (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return path;
        return PhotoKioskBaseUrl + path;
    }

    private static string EscapeJson(string v) => v.Replace("\\", "\\\\").Replace("\"", "\\\"");

    private static string ExtractJsonString(string json, string key)
    {
        Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"(?<value>(?:\\\\.|[^\"])*)\"");
        if (!m.Success) return "";
        return m.Groups["value"].Value.Replace("\\/", "/").Replace("\\\"", "\"").Replace("\\\\", "\\");
    }
}
