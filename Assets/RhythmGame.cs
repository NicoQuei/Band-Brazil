// =====================================================================
//  RhythmGame.cs  —  Mecânica + visual estilo Guitar Hero / Clone Hero
//
//  Tudo é montado por código (não precisa de prefab nem modelo):
//  - Palco: fundo com brilho, holofotes que balançam no ritmo, plateia
//  - Braço da guitarra rolando, trilhos neon, linhas de compasso
//  - Notas redondas com brilho; notas de Poder Estelar em forma de estrela
//  - Notas longas (sustain), faíscas e chamas ao acertar
//  - Poder Estelar: acerte todas as estrelas de uma frase pra encher a
//    barra; aperte ESPAÇO pra ativar (multiplicador em dobro, pista azul)
//  - Pontos, sequência, multiplicador, medidor de rock, nome das partes
//    da música e avisos de sequência
//  - Lê charts do Clone Hero (.chart) com mudança de BPM
//  - Menu: tela inicial -> mapa do Brasil por regiões, uma música por região
//    (com prévia do áudio e escolha de dificuldade)
//  - Conteúdo cultural: ficha de cada música, cartão de cada região e
//    cenário de fundo específico da região durante a música
//  - Palco temático: cores das luzes, da pista e partículas mudam por região
//    (vaga-lumes no Norte, brasas de fogueira no Nordeste, poeira do cerrado
//    no Centro-Oeste, confete no Sudeste, garoa fria no Sul)
//  - ESC no meio da música pausa: continuar, reiniciar, volume, som de erro,
//    sincronia, trocar teclas e voltar ao mapa (tudo salvo no PlayerPrefs)
//  - Barulho de erro ao perder nota ou apertar fora da hora
//  - Modo Carreira: a história da banda pelo Brasil, com mapa da turnê,
//    conversas com retratos, metas por show, fãs e progresso salvo
//  Funciona com o Input Manager antigo e com o novo Input System,
//  e no pipeline padrão ou URP (usa shader unlit, não precisa de luz).
// =====================================================================
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using KeyT = UnityEngine.InputSystem.Key;
#else
using KeyT = UnityEngine.KeyCode;
#endif

[System.Serializable]
public class NoteInfo
{
    [Tooltip("Momento da nota, em segundos desde o início da música")]
    public float time;
    [Tooltip("Pista da nota (0 = verde)")]
    public int lane;
    [Tooltip("Duração da nota longa em segundos (0 = nota normal)")]
    public float length;
    [Tooltip("Frase de Poder Estelar (-1 = nenhuma)")]
    public int phrase = -1;

    public NoteInfo(float time, int lane, float length = 0f, int phrase = -1)
    { this.time = time; this.lane = lane; this.length = length; this.phrase = phrase; }
}

[System.Serializable]
public class SongEntry
{
    [Tooltip("Arquivo notes.chart renomeado para notes.chart.txt")]
    public TextAsset chart;
    public AudioClip audio;
    public Texture2D albumArt;
    [Tooltip("Segundo da música onde começa a prévia no menu")]
    public float previewStart = 30f;
    [Tooltip("norte, nordeste, centro_oeste, sudeste ou sul")]
    public string region = "";
    [Tooltip("Texto da ficha cultural mostrado antes da música (ficha.txt)")]
    public TextAsset ficha;
    [Tooltip("Cenário de fundo desta música (cenario.png). Se vazio, usa o da região")]
    public Texture2D scenery;
    [HideInInspector] public string folder = "";
}

public class RhythmGame : MonoBehaviour
{
    public enum Difficulty { Easy, Medium, Hard, Expert }
    public enum NoteShape { Redondo, Estrela, RetanguloArredondado }

    [Header("Música")]
    public AudioSource music;
    public Texture2D albumArt;
    [Tooltip("Segundos antes da música começar")]
    public float startDelay = 3f;
    [Tooltip("Ajuste fino de sincronia (positivo = notas chegam mais tarde)")]
    public float audioOffset = 0f;

    [Header("Chart do Clone Hero (opcional)")]
    [Tooltip("Arquivo notes.chart renomeado para notes.chart.txt")]
    public TextAsset chartFile;
    public Difficulty difficulty = Difficulty.Medium;

    [Header("Chart manual (usado se não tiver Chart File)")]
    public List<NoteInfo> chart = new List<NoteInfo>();
    public float bpm = 120f;
    public float autoChartLength = 60f;
    public int randomSeed = 42;

    [Header("Menu de músicas")]
    [Tooltip("Título que aparece no menu")]
    public string gameTitle = "ROCK IN BRAZIL";
    [Tooltip("Se ficar vazio, carrega as músicas de Assets/Resources/Musicas (veja lista.txt)")]
    public List<SongEntry> songs = new List<SongEntry>();

    [Header("Modo gravação")]
    public bool recordMode = false;

    [Header("Pista")]
    public int laneCount = 5;
    public float laneSpacing = 1.05f;
    public float noteSpeed = 9f;
    public float trackLength = 20f;
    public bool autoSetupCamera = true;
    public Color[] laneColors =
    {
        new Color(0.10f, 0.85f, 0.20f), // verde
        new Color(0.95f, 0.15f, 0.15f), // vermelho
        new Color(1.00f, 0.88f, 0.10f), // amarelo
        new Color(0.15f, 0.45f, 1.00f), // azul
        new Color(1.00f, 0.50f, 0.05f)  // laranja
    };

    [Header("Palco")]
    public bool stageBackground = true;
    public bool stageLights = true;
    public bool crowd = true;
    public bool hitSparks = true;

    [Header("Formato das notas")]
    public NoteShape noteShape = NoteShape.Redondo;
    [Tooltip("Raio da nota redonda")]
    public float noteRadius = 0.44f;
    [Tooltip("Raio dos botões (redondos) na linha de acerto")]
    public float strikerRadius = 0.44f;
    [Tooltip("Tamanho da estrela (raio das pontas)")]
    public float starSize = 0.6f;
    [Tooltip("Estica a estrela no sentido da pista pra compensar a perspectiva")]
    public float starStretch = 1.35f;
    [Range(0.3f, 0.8f)] public float starInnerRadius = 0.5f;
    [Tooltip("Brilho colorido em volta de cada nota")]
    public bool noteGlow = true;
    public float gemWidth = 0.47f;
    public float gemDepth = 0.27f;
    [Range(2f, 10f)] public float gemSquareness = 4.5f;

    [Header("Controles")]
#if ENABLE_INPUT_SYSTEM
    public Key[] laneKeys = { Key.A, Key.S, Key.D, Key.K, Key.L };
    public Key starPowerKey = Key.Space;
#else
    public KeyCode[] laneKeys = { KeyCode.A, KeyCode.S, KeyCode.D, KeyCode.K, KeyCode.L };
    public KeyCode starPowerKey = KeyCode.Space;
#endif

    [Header("Guitarra / controle (Wii via WiitarThing, Xbox 360, etc.)")]
    [Tooltip("Lê a guitarra (ou um controle) como gamepad de Xbox: verde=A, vermelho=B, amarelo=Y, azul=X, laranja=LB")]
    public bool useGuitar = true;
    [Tooltip("Ligado: segura o traste e PALHETA (sobe/desce) pra tocar, igual Guitar Hero. Desligado: só apertar o traste")]
    public bool requireStrum = true;
    [Tooltip("Mostra no canto da tela se a guitarra/controle foi detectado e quais botões estão apertados")]
    public bool showInputDebug = true;

    [Header("Efeitos de show")]
    [Tooltip("Câmera passa voando por cima da plateia durante a contagem 3, 2, 1")]
    public bool openingCamera = true;

    [Tooltip("Quantidade de pessoas na plateia (diminua se o jogo ficar travando)")]
    [Range(0.2f, 1f)] public float crowdAmount = 1f;

    [Header("Som de erro")]
    [Tooltip("Toca um barulho de guitarra 'abafada' quando erra uma nota")]
    public bool missSound = true;
    [Range(0f, 1f)] public float missVolume = 0.6f;
    [Tooltip("Apertar uma tecla sem nota na hora também conta como erro (quebra a sequência), igual Guitar Hero")]
    public bool wrongPressBreaksStreak = true;

    [Header("Jogabilidade")]
    public float perfectWindow = 0.05f;
    public float goodWindow = 0.12f;
    public int notePoints = 50;
    public float sustainPointsPerSecond = 50f;
    [Tooltip("Pode soltar a nota longa até esses segundos antes do fim que ainda conta como completa")]
    public float sustainReleaseTolerance = 0.25f;
    [Tooltip("Segundos que a barra cheia de Poder Estelar dura")]
    public float starPowerDuration = 16f;
    [Tooltip("Se o medidor de rock zerar, perde a música")]
    public bool canFail = false;
    public bool showJudgments = true;

    // =================================================================
    //  estado interno
    // =================================================================
    class ActiveNote
    {
        public NoteInfo info;
        public Transform gem, tail;
        public MeshFilter mf;
        public Renderer tailR, haloR;
        public bool judged, holding, dropped;
        public float sustainPts;
    }

    // textos "+pontos" que sobem em cima dos botões
    class FloatText { public string text; public int lane; public float time; public Color color; }
    readonly List<FloatText> floats = new List<FloatText>();
    void AddFloat(int lane, string text, Color c) => floats.Add(new FloatText { text = text, lane = lane, time = 0.9f, color = c });

    readonly List<ActiveNote> active = new List<ActiveNote>();
    readonly List<NoteInfo> recorded = new List<NoteInfo>();
    readonly List<float> beatTimes = new List<float>();
    readonly List<bool> beatIsMeasure = new List<bool>();
    readonly List<KeyValuePair<long, double>> tempos = new List<KeyValuePair<long, double>>();
    readonly List<KeyValuePair<float, string>> sections = new List<KeyValuePair<float, string>>();
    int resolution = 192;
    float chartOffset;
    string songName = "", songArtist = "", songCharter = "";

    // Poder Estelar
    readonly Dictionary<int, int> phraseLeft = new Dictionary<int, int>();
    readonly HashSet<int> phraseFailed = new HashSet<int>();
    float starPower;          // 0..1
    bool starActive;
    static readonly Color SPColor = new Color(0.35f, 0.85f, 1f);

    // visual
    Shader shader;
    Texture2D glowTex, sparkTex, ringTex;
    Mesh[] gemMeshes, starMeshes, spGemMeshes, spStarMeshes;
    Material gemMat, strikerMat, tailDeadMat, beatMat, measureMat, haloSPMat, tailSPMat;
    Material[] tailMats, glowMats, haloMats;
    Material glowSPMat;
    Mesh[] strikerMeshes, strikerPressedMeshes;
    MeshFilter[] strikers;
    Transform[] glows;
    Renderer[] glowRenderers;
    ParticleSystem[] sparks;
    float[] glowTimer;
    ActiveNote[] holdingNote;
    Mesh highwayMesh;
    Vector3[] highwayVerts;
    Vector2[] highwayUV;
    Renderer spOverlay;
    Renderer[] rails;
    readonly List<Transform> beatPool = new List<Transform>();
    readonly List<Transform> lightPivots = new List<Transform>();
    readonly List<Renderer> lightRenderers = new List<Renderer>();
    Transform crowdTr;
    GameObject defaultBg;
    Renderer sceneryR;
    Texture2D currentSceneryTex;
    bool sceneryApplied;
    readonly Dictionary<string, Texture2D> sceneryCache = new Dictionary<string, Texture2D>();

    // troca o cenário de fundo pelo da região (ou volta pro fundo padrão)
    // ---------- palco temático por região ----------
    enum Ambient { None, Fireflies, Embers, Dust, Confetti, Drizzle }
    class RegionTheme { public Color[] lights; public Color tint, rail; public Ambient ambient; }
    static readonly RegionTheme[] Themes =
    {
        // Norte: verde-floresta, luzes de mata e rio
        new RegionTheme { lights = new[] { new Color(0.2f, 0.9f, 0.4f), new Color(0.1f, 0.8f, 0.7f), new Color(0.9f, 0.85f, 0.3f) },
                          tint = new Color(0.8f, 1f, 0.85f), rail = new Color(0.3f, 1f, 0.6f), ambient = Ambient.Fireflies },
        // Nordeste: céu laranja do sertão, fogueira de São João
        new RegionTheme { lights = new[] { new Color(1f, 0.55f, 0.1f), new Color(1f, 0.85f, 0.2f), new Color(0.95f, 0.25f, 0.15f) },
                          tint = new Color(1f, 0.85f, 0.7f), rail = new Color(1f, 0.6f, 0.2f), ambient = Ambient.Embers },
        // Centro-Oeste: pôr do sol roxo e rosa de Brasília
        new RegionTheme { lights = new[] { new Color(0.75f, 0.35f, 1f), new Color(1f, 0.4f, 0.6f), new Color(1f, 0.6f, 0.3f) },
                          tint = new Color(0.92f, 0.82f, 1f), rail = new Color(1f, 0.45f, 0.8f), ambient = Ambient.Dust },
        // Sudeste: noite do Rio, azul do mar e cores de carnaval
        new RegionTheme { lights = new[] { new Color(0.2f, 0.6f, 1f), new Color(1f, 0.3f, 0.8f), new Color(0.2f, 1f, 0.9f), new Color(1f, 0.85f, 0.2f) },
                          tint = new Color(0.82f, 0.9f, 1f), rail = new Color(0.3f, 0.8f, 1f), ambient = Ambient.Confetti },
        // Sul: frio do pampa e da serra
        new RegionTheme { lights = new[] { new Color(0.6f, 0.8f, 1f), new Color(0.9f, 0.95f, 1f), new Color(0.5f, 0.6f, 1f) },
                          tint = new Color(0.85f, 0.9f, 1f), rail = new Color(0.8f, 0.9f, 1f), ambient = Ambient.Drizzle },
    };
    int themeIdx = -2;
    Renderer highwayR;
    ParticleSystem ambientPS;
    ParticleSystemRenderer ambientR;
    Material ambientRoundMat, ambientSquareMat;

    void SetTheme(int r)
    {
        if (r == themeIdx) return;
        themeIdx = r;
        RegionTheme th = r >= 0 && r < Themes.Length ? Themes[r] : null;
        if (highwayR != null)
        {
            // cada região tem a sua pista (madeira, terra, neon, couro...)
            highwayR.material.mainTexture = HighwayTexFor(r);
            highwayR.material.color = Color.white;
        }
        ConfigureAmbient(th != null ? th.ambient : Ambient.None);
    }

    void ConfigureAmbient(Ambient type)
    {
        if (ambientPS == null) return;
        ambientPS.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (type == Ambient.None) return;

        var main = ambientPS.main;
        var shape = ambientPS.shape;
        var emission = ambientPS.emission;
        var noise = ambientPS.noise;
        Transform tr = ambientPS.transform;
        ambientR.sharedMaterial = type == Ambient.Confetti ? ambientSquareMat : ambientRoundMat;
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
        noise.enabled = true;

        switch (type)
        {
            case Ambient.Fireflies: // vaga-lumes piscando e flutuando
                tr.position = new Vector3(0f, 3f, 16f);
                shape.scale = new Vector3(40f, 6f, 20f);
                emission.rateOverTime = 25f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(3f, 6f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.4f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.3f);
                main.gravityModifier = 0f;
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.7f, 1f, 0.3f), new Color(1f, 0.95f, 0.4f));
                noise.strength = 0.8f; noise.frequency = 0.4f;
                break;
            case Ambient.Embers: // brasas de fogueira subindo
                tr.position = new Vector3(0f, -1f, 18f);
                shape.scale = new Vector3(45f, 1f, 20f);
                emission.rateOverTime = 40f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(3f, 5f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.6f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.2f);
                main.gravityModifier = -0.12f;
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.4f, 0.05f), new Color(1f, 0.8f, 0.2f));
                noise.strength = 0.6f; noise.frequency = 0.5f;
                break;
            case Ambient.Dust: // poeira seca do cerrado
                tr.position = new Vector3(0f, 3f, 18f);
                shape.scale = new Vector3(45f, 8f, 20f);
                emission.rateOverTime = 30f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 7f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.8f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.14f);
                main.gravityModifier = 0f;
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.8f, 0.6f, 0.6f), new Color(1f, 0.6f, 0.7f, 0.6f));
                noise.strength = 0.4f; noise.frequency = 0.3f;
                break;
            case Ambient.Confetti: // confete de carnaval caindo
                tr.position = new Vector3(0f, 11f, 16f);
                shape.scale = new Vector3(40f, 1f, 18f);
                emission.rateOverTime = 45f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 7f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0f, 0.3f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.2f);
                main.gravityModifier = 0.06f;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.2f, 0.4f), 0f), new GradientColorKey(new Color(1f, 0.85f, 0.1f), 0.25f),
                                  new GradientColorKey(new Color(0.2f, 0.9f, 0.4f), 0.5f), new GradientColorKey(new Color(0.2f, 0.6f, 1f), 0.75f),
                                  new GradientColorKey(new Color(0.8f, 0.3f, 1f), 1f) },
                          new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
                main.startColor = new ParticleSystem.MinMaxGradient(g) { mode = ParticleSystemGradientMode.RandomColor };
                noise.strength = 0.7f; noise.frequency = 0.6f;
                break;
            case Ambient.Drizzle: // garoa fria e neblina
                tr.position = new Vector3(0f, 11f, 16f);
                shape.scale = new Vector3(40f, 1f, 18f);
                emission.rateOverTime = 60f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 6f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0f, 0.2f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.1f);
                main.gravityModifier = 0.05f;
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.9f, 0.95f, 1f, 0.8f), new Color(0.7f, 0.8f, 1f, 0.6f));
                noise.strength = 0.3f; noise.frequency = 0.2f;
                break;
        }
        ambientPS.Play();
    }

    ParticleSystem MakeConfetti(Transform parent)
    {
        GameObject go = new GameObject("ConfeteFinal");
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(0f, 10f, 14f);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.maxParticles = 1500;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 2.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.15f, 0.3f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
        main.gravityModifier = 0.12f;
        var emission = ps.emission;
        emission.rateOverTime = 0f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(34f, 1f, 18f);
        shape.randomDirectionAmount = 1f;
        var noise = ps.noise;
        noise.enabled = true; noise.strength = 0.8f; noise.frequency = 0.6f;
        var rend = go.GetComponent<ParticleSystemRenderer>();
        rend.sharedMaterial = Mat(Texture2D.whiteTexture, Color.white, QCrowd + 1);
        rend.renderMode = ParticleSystemRenderMode.Billboard;
        rend.shadowCastingMode = ShadowCastingMode.Off;
        return ps;
    }

    void BurstConfetti()
    {
        if (confettiPS == null) return;
        Color[] cols = { new Color(1f, 0.2f, 0.4f), new Color(1f, 0.85f, 0.1f), new Color(0.2f, 0.9f, 0.4f), new Color(0.2f, 0.6f, 1f), new Color(0.8f, 0.3f, 1f), Color.white };
        foreach (Color c in cols) confettiPS.Emit(new ParticleSystem.EmitParams { startColor = c }, 90);
    }

    // depois da música: a plateia continua no ritmo comemorando (ou parada, se falhou)
    void UpdateFinishedStage()
    {
        float prev = finBeatClock;
        finBeatClock += Time.deltaTime;
        if (Mathf.Floor(finBeatClock / 0.5f) != Mathf.Floor(prev / 0.5f)) { beatPulse = 1f; measureCount++; }
        else beatPulse = Mathf.Max(0f, beatPulse - Time.deltaTime * 4f);
        UpdateStage(0f);
        UpdateCamera();
        UpdateFireworks();
        UpdateShowFx();
        float k = Time.time - finishTime;
        if (!failed && ResultStars() >= 5 && confettiStage == 0 && k > 0.5f) LaunchFireworks(8);
        if (!failed && ResultStars() >= 4)
        {
            if (confettiStage == 0 && k > 0.8f) { BurstConfetti(); confettiStage = 1; }
            else if (confettiStage == 1 && k > 2.2f) { BurstConfetti(); confettiStage = 2; }
        }
    }

    void BuildAmbient(Transform parent)
    {
        GameObject go = new GameObject("ParticulasRegiao");
        go.transform.SetParent(parent, false);
        ambientPS = go.AddComponent<ParticleSystem>();
        ambientPS.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ambientPS.main;
        main.loop = true;
        main.playOnAwake = false;
        main.maxParticles = 600;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var shape = ambientPS.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.randomDirectionAmount = 1f;
        var col = ambientPS.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
        col.color = grad;
        ambientR = go.GetComponent<ParticleSystemRenderer>();
        ambientR.renderMode = ParticleSystemRenderMode.Billboard;
        ambientR.shadowCastingMode = ShadowCastingMode.Off;
        ambientRoundMat = Mat(sparkTex, Color.white, QCrowd + 1);
        ambientSquareMat = Mat(Texture2D.whiteTexture, Color.white, QCrowd + 1);
    }

    void SetScenery(string region, Texture2D songScenery = null, bool titleLayout = false)
    {
        // na tela inicial a imagem do show (panorama largo) fica com o palco logo acima do fim da pista; nas outras telas volta ao normal
        if (sceneryR != null)
        {
            sceneryR.transform.position = titleLayout ? new Vector3(0f, -0.6f, 45f) : new Vector3(0f, 2f, 45f);
            sceneryR.transform.localScale = titleLayout ? new Vector3(96f, 27f, 1f) : new Vector3(120f, 24f, 1f);
        }
        SetTheme(string.IsNullOrEmpty(region) ? -1 : System.Array.IndexOf(RegionIds, region));
        if (sceneryR == null) return;
        Texture2D tex = songScenery;
        if (tex == null && !string.IsNullOrEmpty(region) && !sceneryCache.TryGetValue(region, out tex))
        {
            tex = Resources.Load<Texture2D>("Cenarios/" + region);
            sceneryCache[region] = tex;
        }
        if (sceneryApplied && tex == currentSceneryTex) return; // já está nesse cenário
        sceneryApplied = true;
        currentSceneryTex = tex;
        sceneryR.gameObject.SetActive(tex != null);
        if (defaultBg != null) defaultBg.SetActive(tex == null);
        if (tex != null) sceneryR.material.mainTexture = tex;
    }
    Vector3 crowdBase;
    Transform cam;
    float beatPulse;          // 1 na batida, cai até 0
    int lastBeatSeen = -1, measureCount;

    // menu (estático = sobrevive ao recarregar a cena)
    static int selectedSong = -1, menuCursor, regionCursor = 3;
    static bool goToMap, fromFreeMode;   // fromFreeMode: volta pra lista do Modo Livre depois da música
    static int listTop, modeCursor;
    static Difficulty selectedDifficulty = Difficulty.Medium;
    bool inMenu;
    float menuClock;
    Transform boardRoot;
    class SongMeta { public string name = "", artist = "", album = "", year = "", charter = ""; public readonly Dictionary<Difficulty, int> counts = new Dictionary<Difficulty, int>(); }
    readonly List<SongMeta> metas = new List<SongMeta>();
    static readonly string[] DiffNames = { "Fácil", "Médio", "Difícil", "Expert" };
    static readonly Color[] DiffColors = { new Color(0.2f, 0.85f, 0.3f), new Color(1f, 0.85f, 0.2f), new Color(1f, 0.45f, 0.15f), new Color(0.75f, 0.35f, 1f) };

#if ENABLE_INPUT_SYSTEM
    static readonly Key kUp = Key.UpArrow, kDown = Key.DownArrow, kLeft = Key.LeftArrow, kRight = Key.RightArrow,
                        kEnter = Key.Enter, kEnter2 = Key.NumpadEnter, kEsc = Key.Escape, kTab = Key.Tab,
                        kSyncMinus = Key.Minus, kSyncPlus = Key.Equals, kSyncMinus2 = Key.NumpadMinus, kSyncPlus2 = Key.NumpadPlus;
    bool Pressed(Key k) => Keyboard.current != null && Keyboard.current[k].wasPressedThisFrame;
#else
    static readonly KeyCode kUp = KeyCode.UpArrow, kDown = KeyCode.DownArrow, kLeft = KeyCode.LeftArrow, kRight = KeyCode.RightArrow,
                            kEnter = KeyCode.Return, kEnter2 = KeyCode.KeypadEnter, kEsc = KeyCode.Escape, kTab = KeyCode.Tab,
                            kSyncMinus = KeyCode.Minus, kSyncPlus = KeyCode.Equals, kSyncMinus2 = KeyCode.KeypadMinus, kSyncPlus2 = KeyCode.KeypadPlus;
    bool Pressed(KeyCode k) => Input.GetKeyDown(k);
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { crowdMeshes = null; bassistFrames = null; drummerFrames = null; wipeInPending = false; selectedSong = -1; menuCursor = 0; regionCursor = 3; goToMap = false; fromFreeMode = false; listTop = 0; selectedDifficulty = Difficulty.Medium; careerMode = false; careerSel = 0; careerDlgShow = -1; careerPlayAfter = false; modeCursor = 0; }

    // mapa do Brasil
    enum MenuPage { Title, Mode, Map, List, Credits, Career, Dialogue }
    MenuPage page;
    static readonly string[] RegionIds = { "norte", "nordeste", "centro_oeste", "sudeste", "sul" };
    static readonly string[] RegionNames = { "Norte", "Nordeste", "Centro-Oeste", "Sudeste", "Sul" };
    static readonly Color[] RegionColors =
    {
        new Color(0.2f, 0.75f, 0.35f), new Color(1f, 0.6f, 0.15f), new Color(0.95f, 0.85f, 0.2f),
        new Color(0.2f, 0.5f, 1f), new Color(0.75f, 0.35f, 1f)
    };
    Texture2D[] regionTex = new Texture2D[5];
    Texture2D mapShadow;
    readonly List<Vector2[]>[] regionPolys = new List<Vector2[]>[5];
    readonly Vector2[] regionLabel = new Vector2[5];
    readonly List<int>[] regionSongs = { new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>() };
    static readonly int[] regionOption = new int[5];   // qual opção de música em cada região
    int RegionSong(int r) => regionSongs[r].Count == 0 ? -1 : regionSongs[r][regionOption[r] % regionSongs[r].Count];
    Texture2D logoTex;
    double demoNextTime;
    System.Random demoRng = new System.Random(3);
    bool mapLoaded;
    readonly string[] regionCulture = new string[5];
    int hoverRegion = -1;

    // tempo e estado do jogo
    double dspStart, realStart, clock;
    float songEnd;
    int nextIndex, beatIndex, sectionIndex;
    bool finished, failed;

    int score, streak, bestStreak, notesHit, notesTotal, misses;
    int perfects, goods, sustainsDone, sustainsTotal, phrasesDone;   // estatísticas pra tela de resultado
    float finishTime;
    int bestBefore;
    bool newRecord;
    Texture2D starTex;
    float sustainScore, rock = 0.5f;
    string lastJudgment = "";
    float judgmentTimer;
    string popup = "", sectionName = "";
    float popupTimer, sectionTimer;
    Color popupColor = Color.white;

    const float HighwayTile = 4f;
    const int QBack = 2990, QLights = 2991, QCrowd = 2992,
              QHighway = 3000, QOverlay = 3001, QRails = 3002, QBeat = 3003, QTail = 3004,
              QHalo = 3005, QStriker = 3006, QGem = 3007, QGlow = 3008, QSparks = 3009, QFade = 3010;

    public float SongTime => (float)clock - audioOffset;
    public int BaseMultiplier => Mathf.Min(1 + streak / 10, 4);
    public int Multiplier => BaseMultiplier * (starActive ? 2 : 1);
    float HighwayWidth => laneCount * laneSpacing + 0.4f;

    // =================================================================
    void Start()
    {
        Time.timeScale = 1f;   // garante que não ficou travado se recarregou a cena pausado
        if (wipeInPending) { wipeInPending = false; wipeMode = 2; wipeStart = Time.unscaledTime; }   // termina a transição da tela anterior
        if (!fontTried) { fontTried = true; uiFont = Resources.Load<Font>("UI/RussoOne-Regular"); }
        if (logoTex == null) logoTex = Resources.Load<Texture2D>("UI/logo");
        LoadSettings();
        sfx = gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false;
        missClip = MakeMissClip();
        tumClip = MakeTumClip();
        laneCount = Mathf.Clamp(laneCount, 1, Mathf.Min(laneKeys.Length, laneColors.Length));

        shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("UI/Default");

        BuildMaterials();
        if (stageBackground) BuildStage();
        BuildBoard();
        if (autoSetupCamera) SetupCamera();
        cam = Camera.main != null ? Camera.main.transform : null;

        // músicas: lista do Inspector ou pasta Resources/Musicas
        if (songs.Count == 0) LoadSongsFromResources();
        if (songs.Count > 0)
        {
            if (music == null) music = gameObject.AddComponent<AudioSource>();
            foreach (SongEntry e in songs) metas.Add(ReadMeta(e.chart));

            if (selectedSong < 0 || selectedSong >= songs.Count) { EnterMenu(); return; }

            SongEntry sel = songs[selectedSong];
            SetScenery(sel.region, sel.scenery);
            fichaText = sel.ficha != null ? sel.ficha.text : null;
            fichaRegion = System.Array.IndexOf(RegionIds, sel.region);
            chartFile = sel.chart;
            music.clip = sel.audio;
            if (sel.albumArt != null) albumArt = sel.albumArt;
            difficulty = selectedDifficulty;
            fichaPreviewAt = sel.previewStart;
            LoadMap();   // pro mapinha do Brasil na ficha
            loadingScreen = true;   // tela de carregamento enquanto o áudio carrega
            loadingStart = Time.time;
        }
        BeginSong();
        SetupLED();
    }

    void BeginSong()
    {
        if (chartFile != null && !recordMode) chart = ParseChart(chartFile.text, difficulty + "Single");
        if (chart.Count == 0 && !recordMode) GenerateChart();
        chart.Sort((a, b) => a.time.CompareTo(b.time));
        notesTotal = chart.Count;
        sustainsTotal = 0;
        foreach (NoteInfo nt in chart) if (nt.length > 0f) sustainsTotal++;
        foreach (NoteInfo n in chart)
            if (n.phrase >= 0) phraseLeft[n.phrase] = (phraseLeft.TryGetValue(n.phrase, out int c) ? c : 0) + 1;

        songEnd = (music != null && music.clip != null) ? music.clip.length
                : chart.Count > 0 ? chart[chart.Count - 1].time + chart[chart.Count - 1].length + 2f
                : autoChartLength;
        if (beatTimes.Count == 0) BuildBeatsFromBpm();

        // já começa a carregar o áudio (enquanto o jogador lê a ficha)
        if (music != null && music.clip != null && music.clip.loadState != AudioDataLoadState.Loaded) music.clip.LoadAudioData();

        // com ficha cultural: espera o jogador ler e apertar ENTER
        if (!string.IsNullOrEmpty(fichaText) && !recordMode) { showingFicha = true; fichaStart = Time.time; return; }
        if (loadingScreen) { pendingPlayback = true; return; }   // começa quando terminar de carregar
        StartPlayback();
    }

    float syncMsgTimer;
    float fichaStart, fichaExitStart, fichaPreviewAt;
    bool fichaExiting, fichaPreviewOn, tumPlayed;
    AudioClip tumClip;
    string fichaText;
    int fichaRegion = -1;
    bool showingFicha;

    // ficha cultural: prévia da música baixinho, palco no ritmo e animação de entrada/saída
    void UpdateFicha()
    {
        float ft = Time.time - fichaStart;
        if (!fichaPreviewOn && !careerMode && music != null && music.clip != null && music.clip.loadState == AudioDataLoadState.Loaded)
        {
            music.loop = false;
            music.volume = 0f;
            music.time = Mathf.Clamp(fichaPreviewAt, 0f, Mathf.Max(0f, music.clip.length - 5f));
            music.Play();
            fichaPreviewOn = true;
        }
        if (fichaPreviewOn)
        {
            float target = fichaExiting ? 0f : 0.35f * musicVolume;
            music.volume = Mathf.MoveTowards(music.volume, target, Time.deltaTime * (fichaExiting ? 1.2f : 0.25f));
        }
        menuClock += Time.deltaTime;
        float bt = fichaPreviewOn && music.isPlaying ? music.time : menuClock;   // batida da prévia
        UpdateBeat(bt);
        UpdateStage(bt);
        ScrollHighway(menuClock * 0.3f);
        UpdateStrikersAndGlow();
        UpdateShowFx();

        // cenário aproximando devagar
        if (sceneryR != null)
            sceneryR.transform.localScale = new Vector3(120f, 24f, 1f) * (1f + 0.05f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(ft / 4f)));
        // "tum" quando a capa entra
        if (!tumPlayed && ft >= 0.3f)
        {
            tumPlayed = true;
            if (sfx != null && tumClip != null) { sfx.pitch = 1f; sfx.PlayOneShot(tumClip, 0.9f); }
        }

        if (fichaExiting)
        {
            if (Time.time - fichaExitStart >= 0.45f) StartPlayback();
            return;
        }
        if (Pressed(kEnter) || Pressed(kEnter2) || StarPowerPressed() || GpEnter()) BeginFichaExit();
        else if (songs.Count > 0 && (Pressed(kEsc) || GpBack())) BackToMenu();
    }

    void BeginFichaExit()
    {
        if (fichaExiting) return;
        fichaExiting = true;
        fichaExitStart = Time.time;
    }

    // bumbo grave ("tum") gerado por código
    AudioClip MakeTumClip()
    {
        int rate = 44100, n = (int)(rate * 0.45f);
        var data = new float[n];
        float ph = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            float f = 45f + 110f * Mathf.Exp(-t * 28f);
            ph += f / rate;
            float env = Mathf.Exp(-t * 6.5f) * Mathf.Clamp01(t * 600f);
            float click = i < rate * 0.004f ? (1f - i / (rate * 0.004f)) * 0.45f : 0f;
            data[i] = Mathf.Clamp(Mathf.Sin(ph * 2f * Mathf.PI) * env * 0.95f + click, -1f, 1f);
        }
        AudioClip clip = AudioClip.Create("Tum", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    static float EaseOut(float x) { x = Mathf.Clamp01(x); return 1f - (1f - x) * (1f - x) * (1f - x); }
    static float EaseOutBack(float x) { x = Mathf.Clamp01(x); float c = x - 1f; return 1f + 2.70158f * c * c * c + 1.70158f * c * c; }

    void StartPlayback()
    {
        showingFicha = false;
        fichaExiting = false;
        lastBeatSeen = -1;
        // relógio da música: segue o relógio do áudio (não o Time.time,
        // que atrasa quando o jogo trava e dessincroniza as notas)
        if (music != null && music.clip != null)
        {
            music.playOnAwake = false;
            music.loop = false;
            music.volume = musicVolume;
            music.Stop();
            music.time = 0f;   // a prévia da ficha mexeu na posição
            if (music.clip.loadState != AudioDataLoadState.Loaded) music.clip.LoadAudioData();
            dspStart = AudioSettings.dspTime + startDelay;
            music.PlayScheduled(dspStart);
        }
        realStart = Time.realtimeSinceStartupAsDouble + startDelay;
        clock = -startDelay;
    }

    void UpdateClock()
    {
        if (music != null && music.clip != null)
        {
            // Usa a posição REAL do áudio tocando (timeSamples). Antes usava só o horário
            // agendado, e se a música demorasse pra carregar e começasse atrasada,
            // as notas ficavam adiantadas a música inteira.
            double target;
            if (music.isPlaying && music.timeSamples > 0)
                target = music.timeSamples / (double)music.clip.frequency;
            else if (clock > 1.0)
            {
                // a música já acabou (o áudio parou): o relógio continua andando sozinho.
                // Antes ele voltava pro zero aqui e a tela de resultado nunca aparecia.
                clock += Time.unscaledDeltaTime;
                return;
            }
            else
                target = System.Math.Min(AudioSettings.dspTime - dspStart, 0.0); // contagem / esperando o áudio começar
            clock += Time.unscaledDeltaTime;                   // avança suave a cada frame
            double drift = target - clock;
            if (System.Math.Abs(drift) > 0.05) clock = target; // corrige se desviou muito
            else clock += drift * 0.1;                         // senão, ajusta aos poucos
        }
        else clock = Time.realtimeSinceStartupAsDouble - realStart;
    }

    void Update()
    {
        if (UpdateWipe()) return;   // tela sendo coberta pela transição: espera
        if (loadingScreen) { UpdateLoading(); return; }
        if (inMenu) { UpdateMenu(); return; }

        if (showingFicha)
        {
            UpdateFicha();
            return;
        }

        if (finished)
        {
            UpdateFinishedStage();
            bool gpReady = Time.time - finishTime > 1.5f;   // evita reiniciar sem querer com a última palhetada
            if (careerEvaluated)
            {
                if (RestartPressed()) ReloadScene();
                else if (Time.time - finishTime > 1f && (Pressed(kEnter) || Pressed(kEnter2) || Pressed(kEsc) || (gpReady && (GpEnter() || GpBack())))) CareerContinue();
            }
            else if (RestartPressed() || (gpReady && GpEnter())) ReloadScene();
            else if (songs.Count > 0 && (Pressed(kEsc) || (gpReady && GpBack()))) BackToMenu();
            return;
        }
        if (rebinding) { UpdateRebind(); return; }
        if (paused) { UpdatePause(); return; }
        if (Pressed(kEsc) || GpPause()) { Pause(); return; }

        UpdateClock();

        // ajuste fino de sincronia durante o jogo: tecla - (notas mais cedo) e + (notas mais tarde)
        if (Pressed(kSyncMinus) || Pressed(kSyncMinus2)) { audioOffset -= 0.01f; syncMsgTimer = 1.5f; SaveSettings(); }
        if (Pressed(kSyncPlus) || Pressed(kSyncPlus2)) { audioOffset += 0.01f; syncMsgTimer = 1.5f; SaveSettings(); }
        if (syncMsgTimer > 0) syncMsgTimer -= Time.deltaTime;

        float t = SongTime;

        UpdateBeat(t);
        UpdateStarPower();
        ScrollHighway(t);
        UpdateBeatLines(t);
        UpdateStage(t);
        if (!recordMode) SpawnNotes(t);
        UpdateNotes(t);
        HandleInput(t);
        if (t > 0f) minRock = Mathf.Min(minRock, rock);
        UpdateStrikersAndGlow();
        UpdateSections(t);
        UpdateCamera();
        UpdateFireworks();
        UpdateShowFx();

        if (judgmentTimer > 0) judgmentTimer -= Time.deltaTime;
        if (popupTimer > 0) popupTimer -= Time.deltaTime;
        if (sectionTimer > 0) sectionTimer -= Time.deltaTime;

        if (canFail && !recordMode && rock <= 0f) { failed = true; Finish(); return; }
        bool noMoreNotes = nextIndex >= chart.Count && active.Count == 0;
        if (t > songEnd && (noMoreNotes || recordMode)) Finish();
    }

    // =================================================================
    //  notas
    // =================================================================
    bool IsStarNote(NoteInfo n) => n.phrase >= 0 && !phraseFailed.Contains(n.phrase);

    Mesh MeshFor(NoteInfo n)
    {
        bool star = IsStarNote(n);
        if (starActive) return star ? spStarMeshes[n.lane] : spGemMeshes[n.lane];
        return star ? starMeshes[n.lane] : gemMeshes[n.lane];
    }

    void SpawnNotes(float t)
    {
        float lookAhead = trackLength / noteSpeed;
        while (nextIndex < chart.Count && chart[nextIndex].time - t <= lookAhead)
        {
            NoteInfo info = chart[nextIndex++];
            if (info.lane < 0 || info.lane >= laneCount) continue;

            var n = new ActiveNote { info = info };

            GameObject gem = new GameObject("Nota");
            n.mf = gem.AddComponent<MeshFilter>();
            n.mf.sharedMesh = MeshFor(info);
            var mr = gem.AddComponent<MeshRenderer>();
            mr.sharedMaterial = gemMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            n.gem = gem.transform;

            if (noteGlow)
            {
                GameObject halo = MakeQuad("Brilho", haloMats[info.lane], gem.transform);
                halo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                float hs = IsStarNote(info) ? starSize * 1.15f : noteRadius;
                halo.transform.localScale = new Vector3(hs * 3f, hs * 3f, 1f);
                halo.transform.localPosition = new Vector3(0f, -0.005f, 0f);
                n.haloR = halo.GetComponent<Renderer>();
            }

            if (info.length > 0f)
            {
                GameObject tail = MakeQuad("Rastro", tailMats[info.lane], null);
                tail.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                n.tail = tail.transform;
                n.tailR = tail.GetComponent<Renderer>();
            }
            active.Add(n);
        }
    }

    void UpdateNotes(float t)
    {
        for (int i = active.Count - 1; i >= 0; i--)
        {
            ActiveNote n = active[i];
            int lane = n.info.lane;
            float x = LaneX(lane);
            float headZ = (n.info.time - t) * noteSpeed;
            float endTime = n.info.time + n.info.length;
            float endZ = Mathf.Min((endTime - t) * noteSpeed, trackLength);

            // nota longa sendo segurada
            if (n.holding)
            {
                bool held = KeyHeld(lane);
                if (t >= endTime || (!held && endTime - t <= sustainReleaseTolerance))
                    CompleteSustain(n);                               // segurou até o fim (ou quase)
                else if (!held)
                {
                    n.holding = false; n.dropped = true; holdingNote[lane] = null;   // soltou cedo demais
                    n.tailR.sharedMaterial = tailDeadMat;
                    if (n.sustainPts >= 1f) AddFloat(lane, "+" + Mathf.RoundToInt(n.sustainPts), new Color(0.7f, 0.7f, 0.7f));
                }
                else
                {
                    float pts = sustainPointsPerSecond * Multiplier * Time.deltaTime;
                    sustainScore += pts;
                    n.sustainPts += pts;
                    glowTimer[lane] = Mathf.Max(glowTimer[lane], 0.15f);
                    if (hitSparks && Random.value < 0.35f) EmitSparks(lane, 1);
                }
            }

            // nota ainda não tocada
            if (!n.judged)
            {
                n.gem.position = new Vector3(x, 0f, headZ);
                n.mf.sharedMesh = MeshFor(n.info);                     // muda se ativar o Poder Estelar
                if (n.haloR != null) n.haloR.sharedMaterial = starActive ? haloSPMat : haloMats[lane];
                if (t - n.info.time > goodWindow)
                {
                    RegisterMiss(n.info);
                    n.judged = true; n.dropped = true;
                    Destroy(n.gem.gameObject); n.gem = null;
                    if (n.tailR != null) n.tailR.sharedMaterial = tailDeadMat;
                }
            }

            // rastro
            if (n.tail != null)
            {
                if (!n.dropped) n.tailR.sharedMaterial = starActive ? tailSPMat : tailMats[lane];
                float startZ = n.holding ? 0f : headZ;
                float len = endZ - startZ;
                if (len <= 0.01f || (!n.holding && n.judged && !n.dropped))
                    n.tail.gameObject.SetActive(false);
                else
                {
                    n.tail.gameObject.SetActive(true);
                    n.tail.position = new Vector3(x, 0.02f, startZ + len / 2f);
                    float w = n.holding ? 0.24f + Mathf.Sin(Time.time * 40f) * 0.05f : 0.2f; // vibra quando segura
                    n.tail.localScale = new Vector3(w, len, 1f);
                }
            }

            bool tailGone = n.tail == null || endZ < -2f || (n.judged && !n.holding && !n.dropped);
            if (n.judged && !n.holding && tailGone)
            {
                if (n.gem != null) Destroy(n.gem.gameObject);
                if (n.tail != null) Destroy(n.tail.gameObject);
                active.RemoveAt(i);
            }
        }
    }

    // =================================================================
    //  entrada e pontuação
    // =================================================================
    void HandleInput(float t)
    {
        if (!recordMode && (StarPowerPressed() || GuitarStarPower())) ActivateStarPower();

        bool strum = GuitarStrum();
#if ENABLE_INPUT_SYSTEM
        bool needStrum = requireStrum;
#else
        bool needStrum = false;
#endif
        for (int lane = 0; lane < laneCount; lane++)
        {
            // teclado: aperta a tecla. Guitarra: segura o traste e palheta (ou só aperta, se requireStrum estiver desligado)
            bool guitarHit = needStrum ? (strum && GuitarHeld(lane)) : GuitarFretDown(lane);
            if (!KeyDown(lane) && !guitarHit) continue;

            if (recordMode)
            {
                recorded.Add(new NoteInfo(Mathf.Round(t * 1000f) / 1000f, lane));
                glowTimer[lane] = 0.25f;
            }
            else TryHit(lane, t);
        }
    }

    void TryHit(int lane, float t)
    {
        ActiveNote best = null;
        foreach (ActiveNote n in active)
        {
            if (n.judged || n.info.lane != lane) continue;
            if (Mathf.Abs(n.info.time - t) > goodWindow) continue;
            if (best == null || n.info.time < best.info.time) best = n;
        }
        if (best == null)
        {
            // apertou sem nota na hora: barulho de erro e quebra a sequência
            if (t >= 0f)
            {
                PlayMiss();
                if (wrongPressBreaksStreak)
                {
                    if (streak >= 25) ShowPopup("SEQUÊNCIA PERDIDA", new Color(1f, 0.4f, 0.4f));
                    streak = 0;
                }
            }
            return;
        }

        float diff = Mathf.Abs(best.info.time - t);
        streak++;
        bestStreak = Mathf.Max(bestStreak, streak);
        notesHit++;
        score += notePoints * Multiplier;
        rock = Mathf.Min(1f, rock + 0.02f);
        if (diff <= perfectWindow) { perfects++; SpawnPerfectRing(lane); } else goods++;
        hitLog.Add(new Vector2(best.info.time, 1f));
        if (showJudgments) ShowJudgment(diff <= perfectWindow ? "PERFEITO!" : "BOM");

        if (streak % 50 == 0) ShowPopup($"SEQUÊNCIA DE {streak} NOTAS!", new Color(1f, 0.85f, 0.3f));
        if (streak % 100 == 0) { LaunchFireworks(6); FirePyro(); }                    // fogos e colunas de fogo a cada 100 seguidas
        if (Mathf.Abs(best.info.time - lastHitNoteTime) < 0.002f) camShake = Mathf.Max(camShake, 0.55f);   // acorde: câmera treme
        lastHitNoteTime = best.info.time;

        // frase de Poder Estelar
        int ph = best.info.phrase;
        if (IsStarNote(best.info) && phraseLeft.ContainsKey(ph) && --phraseLeft[ph] == 0)
        {
            bool wasReady = starPower >= 0.5f;
            starPower = Mathf.Min(1f, starPower + 0.25f);
            if (!starActive && !wasReady && starPower >= 0.5f) ShowPopup($"PODER ESTELAR PRONTO!  [{KeyName(starPowerKey)}]", SPColor);
            else ShowPopup("+ PODER ESTELAR", SPColor);
            phrasesDone++;
        }

        glowTimer[lane] = 0.25f;
        if (hitSparks) EmitSparks(lane, IsStarNote(best.info) ? 26 : 16);
        best.judged = true;
        Destroy(best.gem.gameObject); best.gem = null;

        if (best.info.length > 0f)
        {
            best.holding = true;
            holdingNote[lane] = best;
        }
    }

    void CompleteSustain(ActiveNote n)
    {
        int lane = n.info.lane;
        sustainsDone++;
        n.holding = false;
        holdingNote[lane] = null;
        int bonus = notePoints * Multiplier;               // bônus por segurar até o fim
        score += bonus;
        n.sustainPts += bonus;
        rock = Mathf.Min(1f, rock + 0.02f);
        glowTimer[lane] = 0.25f;
        if (hitSparks) EmitSparks(lane, 22);
        AddFloat(lane, "+" + Mathf.RoundToInt(n.sustainPts), starActive ? SPColor : new Color(1f, 0.9f, 0.4f));
    }

    void RegisterMiss(NoteInfo info)
    {
        misses++;
        hitLog.Add(new Vector2(info.time, 0f));
        PlayMiss();
        if (streak >= 25) ShowPopup("SEQUÊNCIA PERDIDA", new Color(1f, 0.4f, 0.4f));
        streak = 0;
        rock = Mathf.Max(0f, rock - 0.06f);
        if (info.phrase >= 0) phraseFailed.Add(info.phrase); // perdeu a frase de estrelas
        if (showJudgments) ShowJudgment("ERROU");
    }

    void ActivateStarPower()
    {
        if (starActive || starPower < 0.5f) return;
        starActive = true;
        camShake = 1f;
        FirePyro();
        ShowPopup("PODER ESTELAR!", SPColor);
        for (int i = 0; i < laneCount; i++) { glowTimer[i] = 0.25f; if (hitSparks) EmitSparks(i, 20); }
    }

    void UpdateStarPower()
    {
        if (!starActive) return;
        starPower -= Time.deltaTime / starPowerDuration;
        if (starPower <= 0f) { starPower = 0f; starActive = false; }
    }

    void ShowJudgment(string text) { lastJudgment = text; judgmentTimer = 0.5f; }
    void ShowPopup(string text, Color c) { popup = text; popupColor = c; popupTimer = 1.6f; LedMessage(text, c); }

    int ResultStars()
    {
        float pct = notesTotal > 0 ? notesHit * 100f / notesTotal : 0f;
        return failed ? 0 : pct >= 95 ? 5 : pct >= 85 ? 4 : pct >= 70 ? 3 : pct >= 50 ? 2 : 1;
    }

    void Finish()
    {
        finished = true;
        finishTime = Time.time;
        confettiStage = 0;
        if (starRain != null) foreach (ParticleSystem ps in starRain) { var em = ps.emission; em.rateOverTime = 0f; }
        if (music != null) music.Stop();
        score += Mathf.RoundToInt(sustainScore);
        sustainScore = 0;

        // recorde por música + dificuldade (fica salvo no computador)
        string key = "recorde_" + songName + "_" + difficulty;
        bestBefore = PlayerPrefs.GetInt(key, 0);
        newRecord = !recordMode && !failed && score > bestBefore;
        if (newRecord) { PlayerPrefs.SetInt(key, score); PlayerPrefs.Save(); }
        EvaluateCareer();

        if (recordMode && recorded.Count > 0)
        {
            chart = new List<NoteInfo>(recorded);
            Debug.Log($"[RhythmGame] Gravadas {recorded.Count} notas. Ainda em Play: ⋮ do componente > Copy Component; " +
                      "depois de parar: Paste Component Values.");
        }
    }

    // =================================================================
    //  ritmo (batidas), palco e partes da música
    // =================================================================
    void UpdateBeat(float t)
    {
        int last = -1;
        // procura a última batida que já passou (a partir do índice do pool)
        for (int i = Mathf.Max(0, beatIndex - 1); i < beatTimes.Count && beatTimes[i] <= t; i++) last = i;
        if (last >= 0 && last != lastBeatSeen)
        {
            lastBeatSeen = last;
            beatPulse = beatIsMeasure[last] ? 1f : 0.6f;
            if (beatIsMeasure[last]) measureCount++;
        }
        beatPulse = Mathf.Max(0f, beatPulse - Time.deltaTime * 4f);
    }

    void UpdateSections(float t)
    {
        while (sectionIndex < sections.Count && sections[sectionIndex].Key <= t)
        {
            sectionName = sections[sectionIndex].Value;
            sectionTimer = 2.5f;
            sectionIndex++;
        }
    }

    void UpdateStage(float t)
    {
        // como o jogador está indo (só conta durante a música)
        bool playing = !inMenu && !showingFicha && !finished;
        bool s25 = playing && streak >= 25, s50 = playing && streak >= 50;
        bool cheering = finished && !failed && ResultStars() >= 3;
        bool bad = (playing && rock < 0.33f) || (finished && failed);

        // holofotes: balançam e trocam de cor a cada compasso (mais rápidos e fortes com sequência alta)
        float speed = 1f + (s25 ? 0.8f : 0f) + (s50 ? 0.5f : 0f) + (starActive ? 0.8f : 0f) + (cheering ? 1f : 0f) - (bad ? 0.6f : 0f);
        lightPhase += Time.deltaTime * speed;
        for (int i = 0; i < lightPivots.Count; i++)
        {
            float side = i % 2 == 0 ? 1f : -1f;
            float angle = side * 18f + Mathf.Sin(lightPhase * (0.6f + i * 0.13f) + i) * 22f;
            lightPivots[i].localRotation = Quaternion.Euler(0f, 0f, angle);

            Color[] pal = themeIdx >= 0 ? Themes[themeIdx].lights : laneColors;
            Color c = starActive ? SPColor : pal[(measureCount + i) % pal.Length];
            float a = 0.18f + 0.35f * beatPulse + (s25 || cheering ? 0.12f : 0f);
            if (s50 && beatPulse > 0.7f) c = Color.Lerp(c, Color.white, 0.6f);      // flash branco na batida
            if (bad) { c = Color.Lerp(c, new Color(0.9f, 0.15f, 0.1f), 0.75f); a *= 0.45f; }
            c.a = a;
            lightRenderers[i].material.color = c;
        }

        UpdateParLights(s25 || cheering || starActive);

        // clarão branco no fundo a cada batida (sequência de 50+, Poder Estelar ou comemoração)
        if (flashR != null)
        {
            float f = (s50 || starActive || cheering) ? Mathf.Pow(beatPulse, 2f) * (starActive ? 0.22f : 0.16f) : 0f;
            Color fc = starActive ? Color.Lerp(SPColor, Color.white, 0.5f) : Color.white;
            fc.a = f;
            flashR.material.color = fc;
        }

        // pista pegando fogo com multiplicador máximo (4x)
        if (railFire != null)
        {
            bool fire = playing && BaseMultiplier >= 4;
            if (fire != railFireOn)
            {
                railFireOn = fire;
                foreach (ParticleSystem ps in railFire) { var em = ps.emission; em.rateOverTime = fire ? 90f : 0f; }
                if (fire) LedMessage("PISTA EM CHAMAS! 4x", new Color(1f, 0.55f, 0.1f));
            }
        }
        UpdatePerfectRings();

        // chuva de faíscas subindo dos lados da pista no Poder Estelar
        if (starRain != null)
        {
            bool on = starActive && playing;
            if (on != starRainOn)
            {
                starRainOn = on;
                foreach (ParticleSystem ps in starRain) { var em = ps.emission; em.rateOverTime = on ? 70f : 0f; }
            }
        }

        // plateia 3D: pula na batida e se anima conforme o desempenho
        UpdateCrowd();

        // trilhos neon e pista azul no Poder Estelar
        Color railBase = themeIdx >= 0 ? Themes[themeIdx].rail : new Color(0.8f, 0.8f, 0.9f);
        Color railC = starActive ? SPColor : Color.Lerp(railBase, MultColor(BaseMultiplier), BaseMultiplier > 1 ? 0.6f : 0f);
        railC.a = 0.55f + 0.45f * beatPulse;
        foreach (Renderer r in rails) r.material.color = railC;

        if (spOverlay != null)
        {
            Color o = SPColor;
            o.a = starActive ? 0.16f + 0.08f * beatPulse : 0f;
            spOverlay.material.color = o;
        }
    }

    static Color MultColor(int m)
    {
        switch (m)
        {
            case 2: return new Color(1f, 0.6f, 0.1f);
            case 3: return new Color(0.3f, 1f, 0.3f);
            case 4: return new Color(0.8f, 0.4f, 1f);
            default: return Color.white;
        }
    }

    // =================================================================
    //  montagem da cena
    // =================================================================
    void BuildMaterials()
    {
        glowTex = CircleTex(128, (r, y) => new Color(1, 1, 1, Mathf.Pow(1f - r, 2f)));
        sparkTex = CircleTex(32, (r, y) => new Color(1, 1, 1, Mathf.Pow(1f - r, 1.2f)));
        ringTex = CircleTex(256, (r, y) => new Color(1, 1, 1, r > 0.82f && r < 0.97f ? 1f : (r < 0.82f ? 0.55f : 0f)));
        Texture2D white = Texture2D.whiteTexture;

        gemMeshes = new Mesh[laneCount];
        starMeshes = new Mesh[laneCount];
        spGemMeshes = new Mesh[laneCount];
        spStarMeshes = new Mesh[laneCount];
        strikerMeshes = new Mesh[laneCount];
        strikerPressedMeshes = new Mesh[laneCount];
        tailMats = new Material[laneCount];
        glowMats = new Material[laneCount];
        haloMats = new Material[laneCount];

        gemMat = Mat(white, Color.white, QGem);
        strikerMat = Mat(white, Color.white, QStriker);

        for (int i = 0; i < laneCount; i++)
        {
            Color c = laneColors[i];
            gemMeshes[i] = BuildNoteMesh(c, noteShape);
            starMeshes[i] = BuildNoteMesh(c, NoteShape.Estrela);
            spGemMeshes[i] = BuildNoteMesh(SPColor, noteShape);
            spStarMeshes[i] = BuildNoteMesh(SPColor, NoteShape.Estrela);
            strikerMeshes[i] = BuildStrikerMesh(c, false);
            strikerPressedMeshes[i] = BuildStrikerMesh(c, true);
            tailMats[i] = Mat(white, new Color(c.r, c.g, c.b, 0.9f), QTail);
            glowMats[i] = Mat(glowTex, Color.Lerp(c, Color.white, 0.3f), QGlow);
            haloMats[i] = Mat(glowTex, new Color(c.r, c.g, c.b, 0.55f), QHalo);
        }
        tailDeadMat = Mat(white, new Color(0.4f, 0.4f, 0.4f, 0.6f), QTail);
        tailSPMat = Mat(white, new Color(SPColor.r, SPColor.g, SPColor.b, 0.9f), QTail);
        haloSPMat = Mat(glowTex, new Color(SPColor.r, SPColor.g, SPColor.b, 0.6f), QHalo);
        glowSPMat = Mat(glowTex, Color.Lerp(SPColor, Color.white, 0.3f), QGlow);
        beatMat = Mat(white, new Color(1, 1, 1, 0.18f), QBeat);
        measureMat = Mat(white, new Color(1, 1, 1, 0.45f), QBeat);
    }

    void BuildStage()
    {
        Transform stage = new GameObject("Palco").transform;

        // fundo: brilho roxo no horizonte (usado quando não tem cenário)
        GameObject bg = MakeQuad("Fundo", Mat(BackgroundTex(), Color.white, QBack), stage);
        bg.transform.position = new Vector3(0f, 10f, 45f);
        bg.transform.localScale = new Vector3(170f, 60f, 1f);
        defaultBg = bg;

        // cenário da região (Resources/Cenarios/<regiao>.png), trocado por SetScenery
        GameObject sc = MakeQuad("Cenario", Mat(Texture2D.whiteTexture, Color.white, QBack + 1), stage);
        sc.transform.position = new Vector3(0f, 2f, 45f);
        sc.transform.localScale = new Vector3(120f, 24f, 1f);
        sc.SetActive(false);
        sceneryR = sc.GetComponent<Renderer>();

        // holofotes
        if (stageLights)
        {
            Texture2D beam = BeamTex();
            float[] xs = { -12f, 12f, -7f, 7f, -17f, 17f };
            for (int i = 0; i < xs.Length; i++)
            {
                Transform pivot = new GameObject("Holofote" + i).transform;
                pivot.SetParent(stage, false);
                pivot.position = new Vector3(xs[i], 14f, 30f + (i / 2) * 3f);
                GameObject q = MakeQuad("Luz", Mat(beam, Color.white, QLights), pivot);
                q.transform.localPosition = new Vector3(0f, -8f, 0f);
                q.transform.localScale = new Vector3(7f, 16f, 1f);
                lightPivots.Add(pivot);
                lightRenderers.Add(q.GetComponent<Renderer>());
            }
        }

        // plateia 3D (pessoas low-poly geradas por código)
        if (crowd) BuildCrowd3D(stage);

        // banda no palco (baixista e baterista)
        BuildBand(stage);

        // treliças, caixas de som e refletores
        BuildShowStructure(stage);

        // clarão branco do fundo (flash na batida)
        GameObject fl = MakeQuad("Clarao", Mat(glowTex, new Color(1, 1, 1, 0), QBack + 2), stage);
        fl.transform.position = new Vector3(0f, 6f, 44f);
        fl.transform.localScale = new Vector3(150f, 50f, 1f);
        flashR = fl.GetComponent<Renderer>();

        // confete do fim da música (4 ou 5 estrelas)
        confettiPS = MakeConfetti(stage);

        // telão de LED atrás da plateia e colunas de fogo
        BuildLED(stage);
        BuildPyro(stage);

        // fogos de artifício (a cada 100 notas seguidas)
        fireworkPS = MakeFireworks(stage);

        BuildAmbient(stage);
    }

    // =================================================================
    //  plateia 3D e banda (pessoas geradas por código, com esqueleto e animação)
    // =================================================================
    class CrowdPerson
    {
        public Transform tr, lighter;
        public MeshFilter mf;
        public int style, lod, calmAnim, hypeAnim;
        public Mesh current;
        public Vector3 basePos;
        public float offset, threshold, energy, swayPhase;
        public bool up, lit, mosh;
        public float moshAngle, moshRadius, baseYaw;
        public Transform sign;
    }
    readonly List<CrowdPerson> crowdPeople = new List<CrowdPerson>();
    Material crowdMat;
    float crowdExcite = 0.3f, singAlong, moshAmount;
    float camShake, camZoom, lastHitNoteTime = -99f;
    float lightPhase;
    Renderer flashR;
    ParticleSystem[] starRain;
    bool starRainOn;
    ParticleSystem confettiPS;
    int confettiStage;
    float finBeatClock;
    Material lighterMat, phoneMat;

    // relógio das batidas (a plateia e a banda se mexem no ritmo da música)
    float prevCrowdPulse, lastCrowdBeat = -1f, crowdBeatLen = 0.5f;
    int crowdBeatCount;
    float BeatPhase => lastCrowdBeat < 0f ? 0f : Mathf.Clamp01((Time.time - lastCrowdBeat) / crowdBeatLen);

    // ---------- montagem das malhas ----------
    // sombreado "assado" nas cores dos vértices (luz do palco de frente e de cima + contorno iluminado)
    class PersonBuilder
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Color> c = new List<Color>();
        static readonly Vector3 Light = new Vector3(0.35f, 0.6f, -0.72f).normalized;
        public Vector3 View = new Vector3(0f, -0.35f, 1f).normalized;   // direção da câmera (no espaço da pessoa)
        public float Dim = 1f;

        Color Shade(Vector3 n, Vector3 pos, Color col)
        {
            n = n.normalized;
            float lit = Mathf.Max(0f, Vector3.Dot(n, Light));
            float rim = Mathf.Pow(1f - Mathf.Abs(Vector3.Dot(n, View)), 3f) * 0.3f;
            float ao = 0.72f + 0.28f * Mathf.Clamp01(pos.y / 1.1f);                 // mais escuro perto do chão
            float hemi = n.y * 0.5f + 0.5f;
            float ar = Mathf.Lerp(0.36f, 0.27f, hemi), ag = Mathf.Lerp(0.26f, 0.3f, hemi), ab = Mathf.Lerp(0.24f, 0.42f, hemi);   // chão quente / céu frio
            float l = 0.72f * lit;
            Color sc = (new Color(col.r * (ar + l), col.g * (ag + l), col.b * (ab + l), 1f) * ao + new Color(rim, rim, rim * 1.1f, 0f)) * Dim;
            sc.a = 1f;
            return sc;
        }

        // triângulo com normal de face (superfície reta)
        public void Tri(Vector3 a, Vector3 b, Vector3 d, Color col)
        {
            Vector3 n = Vector3.Cross(b - a, d - a);
            if (Vector3.Dot(n, View) > 0f) n = n * -1f;
            Color sc = Shade(n, (a + b + d) * (1f / 3f), col);
            v.Add(a); v.Add(b); v.Add(d);
            c.Add(sc); c.Add(sc); c.Add(sc);
        }

        // triângulo com normal em cada vértice (superfície arredondada, sem "facetas")
        public void TriN(Vector3 a, Vector3 b, Vector3 d, Vector3 na, Vector3 nb, Vector3 nd, Color col)
        {
            v.Add(a); v.Add(b); v.Add(d);
            c.Add(Shade(na, a, col)); c.Add(Shade(nb, b, col)); c.Add(Shade(nd, d, col));
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 d, Vector3 e, Color col) { Tri(a, b, d, col); Tri(a, d, e, col); }

        public void Box(Vector3 mn, Vector3 mx, Color col)
        {
            Vector3 a = new Vector3(mn.x, mn.y, mn.z), b = new Vector3(mx.x, mn.y, mn.z), c2 = new Vector3(mx.x, mn.y, mx.z), d = new Vector3(mn.x, mn.y, mx.z);
            Vector3 e = new Vector3(mn.x, mx.y, mn.z), f = new Vector3(mx.x, mx.y, mn.z), g = new Vector3(mx.x, mx.y, mx.z), h = new Vector3(mn.x, mx.y, mx.z);
            Quad(e, h, g, f, col); Quad(a, b, c2, d, col); Quad(a, e, f, b, col);
            Quad(c2, g, h, d, col); Quad(d, h, e, a, col); Quad(b, f, g, c2, col);
        }

        // cilindro (seção elíptica) de p0 até p1, com normais suaves
        public void Cyl(Vector3 p0, Vector3 p1, float r0, float r1, Color col, int sides = 7, float sx = 1f, float sz = 1f, bool cap = true)
        {
            Vector3 axis = (p1 - p0).normalized;
            Vector3 side = Mathf.Abs(axis.y) > 0.9f ? Vector3.right : Vector3.Cross(axis, Vector3.up).normalized;
            Vector3 fwd = Vector3.Cross(side, axis).normalized;
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 d0 = side * (Mathf.Cos(a0) * sx) + fwd * (Mathf.Sin(a0) * sz);
                Vector3 d1 = side * (Mathf.Cos(a1) * sx) + fwd * (Mathf.Sin(a1) * sz);
                Vector3 n0 = side * (Mathf.Cos(a0) / sx) + fwd * (Mathf.Sin(a0) / sz);
                Vector3 n1 = side * (Mathf.Cos(a1) / sx) + fwd * (Mathf.Sin(a1) / sz);
                Vector3 A = p0 + d0 * r0, B = p1 + d0 * r1, C = p1 + d1 * r1, D = p0 + d1 * r0;
                TriN(A, B, C, n0, n0, n1, col);
                TriN(A, C, D, n0, n1, n1, col);
                if (cap) TriN(p1, C, B, axis, axis, axis, col);
            }
        }

        // elipsoide (raios diferentes em x, y, z); minLat > -1 corta a parte de baixo (cabelo, boné)
        // recorte opcional: pula a parte do rosto (frente e abaixo da testa) — usado no cabelo e no boné
        public Vector3 CutFwd, CutUp;
        public bool UseCut;

        public void Ellipsoid(Vector3 ctr, Vector3 r, Color col, float minLat = -1f, int lon = 10, int lat = 7)
        {
            for (int j = 0; j < lat; j++)
            {
                float t0 = -Mathf.PI / 2f + j * Mathf.PI / lat, t1 = -Mathf.PI / 2f + (j + 1) * Mathf.PI / lat;
                if (Mathf.Sin(t1) < minLat) continue;
                for (int i = 0; i < lon; i++)
                {
                    float a0 = i * Mathf.PI * 2f / lon, a1 = (i + 1) * Mathf.PI * 2f / lon;
                    Vector3 u00 = U(t0, a0), u10 = U(t1, a0), u11 = U(t1, a1), u01 = U(t0, a1);
                    if (UseCut)
                    {
                        Vector3 um = (u00 + u11) * 0.5f;
                        if (Vector3.Dot(um, CutFwd) > 0.3f && Vector3.Dot(um, CutUp) < 0.55f) continue;   // rosto fica livre
                    }
                    Vector3 P00 = ctr + Mul(u00, r), P10 = ctr + Mul(u10, r), P11 = ctr + Mul(u11, r), P01 = ctr + Mul(u01, r);
                    Vector3 N00 = Div(u00, r), N10 = Div(u10, r), N11 = Div(u11, r), N01 = Div(u01, r);
                    TriN(P00, P10, P11, N00, N10, N11, col);
                    TriN(P00, P11, P01, N00, N11, N01, col);
                }
            }
        }
        public void Sphere(Vector3 ctr, float r, Color col, float sy = 1f, float minLat = -1f, int lon = 8, int lat = 6)
            => Ellipsoid(ctr, new Vector3(r, r * sy, r), col, minLat, lon, lat);

        static Vector3 U(float t, float a) => new Vector3(Mathf.Cos(t) * Mathf.Cos(a), Mathf.Sin(t), Mathf.Cos(t) * Mathf.Sin(a));
        static Vector3 Mul(Vector3 a, Vector3 b) => new Vector3(a.x * b.x, a.y * b.y, a.z * b.z);
        static Vector3 Div(Vector3 a, Vector3 b) => new Vector3(a.x / b.x, a.y / b.y, a.z / b.z);

        public Mesh Build()
        {
            // sem escrita de profundidade: desenha os triângulos do mais longe pro mais perto
            int n = v.Count / 3;
            var order = new List<int>(n);
            var depth = new float[n];
            for (int i = 0; i < n; i++) { order.Add(i); depth[i] = Vector3.Dot(v[i * 3] + v[i * 3 + 1] + v[i * 3 + 2], View); }
            order.Sort((a, b) => depth[b].CompareTo(depth[a]));
            var vv = new List<Vector3>(n * 3); var cc = new List<Color32>(n * 3); var tt = new List<int>(n * 3);
            foreach (int i in order)
                for (int k = 0; k < 3; k++) { tt.Add(vv.Count); vv.Add(v[i * 3 + k]); cc.Add(c[i * 3 + k]); }
            var m = new Mesh();
            m.SetVertices(vv); m.SetColors(cc); m.SetTriangles(tt, 0); m.RecalculateBounds();
            m.UploadMeshData(true);   // libera a cópia na memória (só a placa de vídeo guarda)
            return m;
        }
    }

    // ---------- esqueleto ----------
    // espaço da pessoa: frente = -z, esquerda dela = +x, pés no y = 0
    struct Pose
    {
        public Vector3 pelvis, chest, neckTop, head;
        public Vector3 shL, elL, haL, shR, elR, haR;
        public Vector3 hipL, knL, ftL, hipR, knR, ftR;
        public float headPitch, headRoll;   // graus (pitch positivo = cabeça pra frente/baixo; roll = inclinação pro lado)
        public Vector3 hairSwing;           // balanço do cabelo comprido (acompanha o movimento atrasado)
        public bool hornsL;                 // mão esquerda fazendo "chifrinho" do rock
    }

    struct PersonStyle
    {
        public Color shirt, skin, hair, pants, shoes, accent, jacket;
        public int hairStyle;   // 0 curto, 1 comprido, 2 boné, 3 black power, 4 coque, 5 raspado, 6 gorro
        public int sleeves;     // 0 regata, 1 curta, 2 comprida
        public int outfit;      // 0 camiseta, 1 jaqueta aberta, 2 vestido
        public bool female, shorts, print, glasses, beard;
        public float girth;     // 0.9 magro, 1 normal, 1.2 mais forte
    }

    static Vector3 Knee(Vector3 hip, Vector3 foot)
    {
        const float seg = 0.45f;
        Vector3 mid = (hip + foot) * 0.5f;
        float half = (hip - foot).magnitude * 0.5f;
        float bend = Mathf.Sqrt(Mathf.Max(0f, seg * seg - half * half));
        return mid + new Vector3(0f, 0f, -bend);   // joelho dobra pra frente
    }

    // cotovelo: ponto entre ombro e mão, dobrando pro lado da "dica"
    static Vector3 Elbow(Vector3 s, ref Vector3 h, Vector3 hint)
    {
        const float seg = 0.29f;
        Vector3 d = h - s;
        float L = d.magnitude;
        if (L > seg * 1.98f) { h = s + d * (seg * 1.98f / L); d = h - s; L = seg * 1.98f; }
        Vector3 dir = d * (1f / Mathf.Max(L, 0.0001f));
        Vector3 perp = (hint - dir * Vector3.Dot(hint, dir)).normalized;
        float bend = Mathf.Sqrt(Mathf.Max(0f, seg * seg - (L * 0.5f) * (L * 0.5f)));
        return s + d * 0.5f + perp * bend;
    }

    static Pose BasePose(bool female, float crouch, float leanX, float pitch)
    {
        var p = new Pose();
        float drop = crouch * 0.14f;
        float sw = female ? 0.17f : 0.2f, hw = female ? 0.1f : 0.09f;
        p.pelvis = new Vector3(leanX * 0.3f, 0.96f - drop, 0.01f);
        p.chest = new Vector3(leanX, 1.4f - drop, 0f);
        p.neckTop = p.chest + new Vector3(leanX * 0.15f, 0.12f, 0f);
        p.headPitch = pitch;
        p.hairSwing = new Vector3(-leanX * 2.2f, 0f, 0f);
        float pr = pitch * Mathf.Deg2Rad;
        p.head = p.neckTop + new Vector3(0f, 0.11f * Mathf.Cos(pr), -0.11f * Mathf.Sin(pr));
        p.shL = p.chest + new Vector3(sw, 0.02f, 0f);
        p.shR = p.chest + new Vector3(-sw, 0.02f, 0f);
        p.hipL = p.pelvis + new Vector3(hw, -0.05f, 0f);
        p.hipR = p.pelvis + new Vector3(-hw, -0.05f, 0f);
        p.ftL = new Vector3(0.12f, 0.06f, 0f);
        p.ftR = new Vector3(-0.12f, 0.06f, 0f);
        p.knL = Knee(p.hipL, p.ftL);
        p.knR = Knee(p.hipR, p.ftR);
        p.haL = p.shL + new Vector3(0.03f, -0.53f, -0.04f);
        p.haR = p.shR + new Vector3(-0.03f, -0.53f, -0.04f);
        p.elL = Elbow(p.shL, ref p.haL, new Vector3(0.2f, 0f, 1f));
        p.elR = Elbow(p.shR, ref p.haR, new Vector3(-0.2f, 0f, 1f));
        return p;
    }

    void SetArms(ref Pose p, Vector3 handL, Vector3 hintL, Vector3 handR, Vector3 hintR)
    {
        p.haL = handL; p.elL = Elbow(p.shL, ref p.haL, hintL);
        p.haR = handR; p.elR = Elbow(p.shR, ref p.haR, hintR);
    }

    // animações da plateia (ph de 0 a 1). Duram 1 batida, menos 1, 3 e 8 que duram 2 batidas.
    //  calmas:   0 batendo palma, 1 balançando tranquilo, 8 braços cruzados balançando a cabeça
    //  animadas: 2 pulando com os punhos pra cima, 3 acenando os braços em "V", 4 celular/isqueiro pra cima,
    //            5 bate-cabeça (headbang) com chifrinho, 6 pogo (pulando reto, braços soltos), 7 palma em cima da cabeça
    static bool AnimTwoBeats(int anim) => anim == 1 || anim == 3 || anim == 8 || anim == 9;
    static bool AnimJumps(int anim) => anim == 2 || anim == 6;

    Pose CrowdPose(int anim, float ph, bool female)
    {
        float tau = Mathf.PI * 2f;
        Pose p;
        switch (anim)
        {
            case 0:
            {
                float open = Mathf.Sin(Mathf.PI * ph);                       // 0 = mãos juntas (palma na batida)
                p = BasePose(female, 0.16f * (1f - open), 0f, 7f * (1f - open));
                SetArms(ref p, new Vector3(0.03f + 0.17f * open, 1.26f + 0.05f * open, -0.3f), new Vector3(1f, -0.6f, 0.2f),
                               new Vector3(-0.03f - 0.17f * open, 1.26f + 0.05f * open, -0.3f), new Vector3(-1f, -0.6f, 0.2f));
                p.headRoll = 4f * Mathf.Sin(tau * ph);
                break;
            }
            case 1:
            {
                float s = Mathf.Sin(tau * ph), bob = 0.5f + 0.5f * Mathf.Cos(2f * tau * ph);
                p = BasePose(female, 0.12f * bob, 0.035f * s, 6f * bob);
                SetArms(ref p, p.shL + new Vector3(0.03f, -0.52f, -0.06f + 0.06f * s), new Vector3(0.2f, 0f, 1f),
                               p.shR + new Vector3(-0.03f, -0.52f, -0.06f - 0.06f * s), new Vector3(-0.2f, 0f, 1f));
                p.headRoll = -8f * s;
                p.hairSwing = new Vector3(-0.06f * Mathf.Sin(tau * ph - 0.6f), 0f, 0f);
                break;
            }
            case 2:
            {
                float e = 0.5f + 0.5f * Mathf.Cos(tau * ph);                  // 1 na batida (punho lá em cima)
                float land = Mathf.Max(0f, Mathf.Sin(tau * (ph - 0.5f)));     // agacha depois de cair do pulo
                p = BasePose(female, 0.5f * land, 0f, -6f * e + 8f * land);
                float y = 1.72f + 0.42f * e;
                SetArms(ref p, new Vector3(0.27f, y, -0.16f + 0.06f * e), new Vector3(1f, 0f, 0.4f),
                               new Vector3(-0.27f, y, -0.16f + 0.06f * e), new Vector3(-1f, 0f, 0.4f));
                p.hairSwing = new Vector3(0f, 0.08f * Mathf.Sin(tau * ph), 0f);   // cabelo sobe e desce no pulo
                break;
            }
            case 3:
            {
                float s = Mathf.Sin(tau * ph), bob = 0.5f + 0.5f * Mathf.Cos(2f * tau * ph);
                p = BasePose(female, 0.16f * bob, 0.05f * s, -4f);
                float y = 2.02f - 0.05f * Mathf.Abs(s);
                SetArms(ref p, new Vector3(0.44f + 0.2f * s, y, -0.08f), new Vector3(1f, -0.3f, 0f),
                               new Vector3(-0.44f + 0.2f * s, y, -0.08f), new Vector3(-1f, -0.3f, 0f));
                p.headRoll = -6f * s;
                p.hairSwing = new Vector3(-0.08f * Mathf.Sin(tau * ph - 0.7f), 0f, 0f);
                break;
            }
            case 4:
            {
                float e = 0.5f + 0.5f * Mathf.Cos(tau * ph);
                p = BasePose(female, 0.14f * (1f - e), 0f, -3f);
                SetArms(ref p, new Vector3(0.3f, 2.04f + 0.03f * Mathf.Sin(tau * ph), -0.12f), new Vector3(1f, 0f, 0.2f),
                               new Vector3(-0.28f, 1.52f + 0.26f * e, -0.24f), new Vector3(-1f, -0.4f, 0f));
                break;
            }
            case 5:
            {
                // bate-cabeça: a cabeça desce forte na batida, o tronco acompanha
                float bang = Mathf.Pow(0.5f + 0.5f * Mathf.Cos(tau * ph), 1.5f);
                p = BasePose(female, 0.3f * bang, 0f, -12f + 50f * bang);
                p.chest += new Vector3(0f, -0.04f * bang, -0.07f * bang);
                p.neckTop += new Vector3(0f, -0.05f * bang, -0.1f * bang);
                p.head += new Vector3(0f, -0.06f * bang, -0.12f * bang);
                p.shL += new Vector3(0f, -0.04f * bang, -0.07f * bang); p.shR += new Vector3(0f, -0.04f * bang, -0.07f * bang);
                SetArms(ref p, new Vector3(0.3f, 2.0f - 0.1f * bang, -0.2f - 0.1f * bang), new Vector3(1f, 0f, 0.3f),
                               new Vector3(-0.24f, 1.05f + 0.1f * bang, -0.25f), new Vector3(-1f, -0.3f, 0.5f));
                p.hornsL = true;
                p.hairSwing = new Vector3(0f, 0.12f * (0.5f - bang), -0.18f * (1f - bang));   // cabelo chicoteia
                break;
            }
            case 6:
            {
                // pogo: pula reto, braços soltos balançando
                float land = Mathf.Max(0f, Mathf.Sin(tau * (ph - 0.5f)));
                float s = Mathf.Sin(tau * ph);
                p = BasePose(female, 0.45f * land, 0f, 4f * land);
                SetArms(ref p, p.shL + new Vector3(0.12f, -0.38f + 0.18f * s, -0.12f), new Vector3(1f, -0.2f, 0.4f),
                               p.shR + new Vector3(-0.12f, -0.38f - 0.18f * s, -0.12f), new Vector3(-1f, -0.2f, 0.4f));
                p.hairSwing = new Vector3(0f, 0.08f * s, 0f);
                break;
            }
            case 7:
            {
                // palma em cima da cabeça
                float open = Mathf.Sin(Mathf.PI * ph);
                p = BasePose(female, 0.18f * (1f - open), 0f, -8f);
                SetArms(ref p, new Vector3(0.04f + 0.2f * open, 2.08f - 0.06f * open, -0.12f), new Vector3(1f, 0f, 0.3f),
                               new Vector3(-0.04f - 0.2f * open, 2.08f - 0.06f * open, -0.12f), new Vector3(-1f, 0f, 0.3f));
                break;
            }
            case 9:
            {
                // refrão: todo mundo com as mãos pra cima balançando junto de um lado pro outro
                float s = Mathf.Sin(tau * ph), bob = 0.5f + 0.5f * Mathf.Cos(2f * tau * ph);
                p = BasePose(female, 0.1f * bob, 0.06f * s, -10f);
                SetArms(ref p, new Vector3(0.3f + 0.24f * s, 2.06f - 0.04f * Mathf.Abs(s), -0.1f), new Vector3(1f, -0.2f, 0f),
                               new Vector3(-0.3f + 0.24f * s, 2.06f - 0.04f * Mathf.Abs(s), -0.1f), new Vector3(-1f, -0.2f, 0f));
                p.headRoll = -10f * s;
                p.hairSwing = new Vector3(-0.07f * Mathf.Sin(tau * ph - 0.6f), 0f, 0f);
                break;
            }
            default:
            {
                // braços cruzados, balançando a cabeça no ritmo
                float nod = 0.5f + 0.5f * Mathf.Cos(2f * tau * ph), s = Mathf.Sin(tau * ph);
                p = BasePose(female, 0.06f * nod, 0.015f * s, 3f + 14f * nod);
                SetArms(ref p, new Vector3(-0.12f, 1.2f, -0.2f), new Vector3(1f, -0.8f, 0f),
                               new Vector3(0.12f, 1.24f, -0.22f), new Vector3(-1f, -0.8f, 0f));
                break;
            }
        }
        return p;
    }

    // corpo inteiro a partir do esqueleto. det 1 = detalhado (perto), 0 = mais simples (longe)
    static void BuildBody(PersonBuilder b, PersonStyle st, Pose p, int det)
    {
        int cs = det == 1 ? 9 : 5, lon = det == 1 ? 12 : 7, lat = det == 1 ? 9 : 5;
        float g = st.girth <= 0f ? 1f : st.girth;
        Color pants = st.pants, skin = st.skin, shirt = st.shirt;
        bool dress = st.outfit == 2;
        Color shin = st.shorts || dress ? skin : pants, thigh = dress ? skin : pants;
        Color upperArm = st.sleeves == 0 ? skin : (st.outfit == 1 ? st.jacket : shirt);
        Color foreArm = st.sleeves == 2 || st.outfit == 1 ? (st.outfit == 1 ? st.jacket : shirt) : skin;
        Color torsoSide = st.outfit == 1 ? st.jacket : shirt;

        // pernas e tênis
        foreach (var leg in new[] { new[] { p.hipL, p.knL, p.ftL }, new[] { p.hipR, p.knR, p.ftR } })
        {
            b.Cyl(leg[0], leg[1], 0.085f * g, 0.068f * g, thigh, cs, 1f, 1f, false);
            if (det == 1) b.Sphere(leg[1], 0.066f * g, shin, 1f, -1f, lon - 2, lat - 2);
            if (st.shorts && !dress) b.Cyl(leg[0], Vector3.Lerp(leg[0], leg[1], 0.75f), 0.092f * g, 0.08f * g, pants, cs, 1f, 1f, true);
            b.Cyl(leg[1], leg[2] + new Vector3(0f, 0.05f, 0f), 0.062f * g, 0.048f, shin, cs, 1f, 1f, false);
            b.Ellipsoid(leg[2] + new Vector3(0f, -0.01f, -0.05f), new Vector3(0.056f, 0.046f, 0.112f), st.shoes, -1f, Mathf.Max(5, lon - 4), Mathf.Max(3, lat - 2));
            if (det == 1) b.Ellipsoid(leg[2] + new Vector3(0f, -0.045f, -0.05f), new Vector3(0.058f, 0.012f, 0.115f), new Color(0.92f, 0.92f, 0.9f), -1f, 6, 3);   // sola
        }

        // quadril, cintura e peito
        float hipR = (st.female ? 0.17f : 0.155f) * g, waistR = (st.female ? 0.13f : 0.145f) * g, chestR = (st.female ? 0.16f : 0.19f) * g;
        Vector3 waist = Vector3.Lerp(p.pelvis, p.chest, 0.45f);
        b.Ellipsoid(p.pelvis, new Vector3(hipR, 0.1f, 0.11f * g), dress ? st.accent : pants, -1f, lon, lat - 2);
        if (dress)   // saia do vestido abrindo até o joelho
            b.Cyl(p.pelvis + new Vector3(0f, 0.03f, 0f), Vector3.Lerp(p.knL, p.knR, 0.5f) + new Vector3(0f, 0.04f, 0f), hipR * 1.02f, hipR * 1.45f, st.accent, cs + 2, 1.1f, 0.85f, true);
        b.Cyl(p.pelvis + new Vector3(0f, 0.02f, 0f), waist, (st.female ? 0.155f : 0.15f) * g, waistR, dress ? st.accent : torsoSide, cs, 1.12f, 0.7f, false);
        b.Cyl(waist, p.chest + new Vector3(0f, 0.04f, 0f), waistR, chestR, dress ? st.accent : torsoSide, cs, 1.15f, 0.68f, true);
        if (st.outfit == 1)
        {
            // jaqueta aberta: camiseta aparecendo na frente
            Vector3 mid = Vector3.Lerp(waist, p.chest, 0.4f);
            b.Ellipsoid(mid + new Vector3(0f, 0f, -0.085f * g), new Vector3(0.075f, 0.24f, 0.04f), shirt, -1f, lon - 2, lat);
            if (det == 1)
                for (int sd = -1; sd <= 1; sd += 2)   // gola
                    b.Cyl(p.chest + new Vector3(sd * 0.06f, 0.03f, -0.07f), p.chest + new Vector3(sd * 0.13f, -0.05f, -0.1f), 0.022f, 0.02f, st.jacket * 0.85f, 5);
        }
        // trapézio (ombros caídos de verdade, não um cano) e gola
        b.Ellipsoid(p.chest + new Vector3(0f, 0.045f, 0.015f), new Vector3(0.135f * g, 0.055f, 0.075f * g), dress ? st.accent : torsoSide, -1f, lon - 2, lat - 3);
        if (st.female)   // busto
            for (int sd = -1; sd <= 1; sd += 2)
                b.Ellipsoid(Vector3.Lerp(waist, p.chest, 0.62f) + new Vector3(sd * 0.058f, 0f, -0.095f * g), new Vector3(0.062f, 0.058f, 0.05f), dress ? st.accent : (st.outfit == 1 ? shirt : torsoSide), -1f, lon - 3, lat - 3);
        if (!dress)
            b.Cyl(p.pelvis + new Vector3(0f, 0.035f, 0f), p.pelvis + new Vector3(0f, 0.06f, 0f), 0.158f * g, 0.156f * g, new Color(0.12f, 0.1f, 0.08f), cs, 1.12f, 0.72f, false);   // cinto
        if (st.print && st.outfit == 0)   // estampa da camiseta
            b.Ellipsoid(Vector3.Lerp(waist, p.chest, 0.55f) + new Vector3(0f, 0f, -0.125f * g), new Vector3(0.075f, 0.06f, 0.012f), st.accent, -1f, 8, 5);

        // ombros e braços
        bool left = true;
        foreach (var arm in new[] { new[] { p.shL, p.elL, p.haL }, new[] { p.shR, p.elR, p.haR } })
        {
            b.Sphere(arm[0] + new Vector3(arm[0].x > p.chest.x ? -0.015f : 0.015f, 0f, 0f), 0.066f * g, st.sleeves == 0 && st.outfit != 1 ? skin : torsoSide, 1f, -1f, lon - 2, lat - 2);
            if (st.sleeves == 1 && st.outfit != 1)
            {
                Vector3 cut = Vector3.Lerp(arm[0], arm[1], 0.5f);
                b.Cyl(arm[0], cut, 0.068f * g, 0.062f * g, shirt, cs, 1f, 1f, true);
                b.Cyl(cut, arm[1], 0.052f * g, 0.047f * g, skin, cs, 1f, 1f, false);
            }
            else b.Cyl(arm[0], arm[1], 0.06f * g, 0.048f * g, upperArm, cs, 1f, 1f, false);
            if (det == 1) b.Sphere(arm[1], 0.048f * g, upperArm, 1f, -1f, lon - 4, lat - 3);
            b.Cyl(arm[1], arm[2], 0.046f * g, 0.036f, foreArm, cs, 1f, 1f, false);
            // mão: palma + polegar (ou "chifrinho" do rock: indicador e mindinho pra cima)
            Vector3 dir = (arm[2] - arm[1]).normalized;
            b.Ellipsoid(arm[2] + dir * 0.02f, new Vector3(0.042f, 0.05f, 0.032f), skin, -1f, Mathf.Max(5, lon - 4), Mathf.Max(3, lat - 2));
            if (det == 1)
            {
                Vector3 side = Vector3.Cross(dir, new Vector3(0f, 0f, 1f)).normalized;
                b.Sphere(arm[2] + side * (left ? 0.035f : -0.035f) + dir * 0.01f, 0.017f, skin, 1.4f, -1f, 5, 3);   // polegar
                if (left && p.hornsL)
                {
                    b.Cyl(arm[2] + dir * 0.05f + side * 0.025f, arm[2] + dir * 0.13f + side * 0.03f, 0.011f, 0.009f, skin, 5);
                    b.Cyl(arm[2] + dir * 0.05f - side * 0.025f, arm[2] + dir * 0.13f - side * 0.03f, 0.011f, 0.009f, skin, 5);
                }
            }
            left = false;
        }

        // pescoço e cabeça (com rosto)
        b.Cyl(p.chest + new Vector3(0f, 0.02f, 0f), p.neckTop + new Vector3(0f, 0.02f, 0f), 0.052f * g, 0.048f * g, skin * 0.92f, cs, 1f, 1f, false);
        float pr = p.headPitch * Mathf.Deg2Rad, rr = p.headRoll * Mathf.Deg2Rad;
        Vector3 up = new Vector3(Mathf.Sin(rr) * Mathf.Cos(pr), Mathf.Cos(pr) * Mathf.Cos(rr), -Mathf.Sin(pr)).normalized;
        Vector3 fwd = new Vector3(0f, -Mathf.Sin(pr), -Mathf.Cos(pr));
        Vector3 right = Vector3.Cross(up, fwd).normalized;   // aponta pra +x (esquerda dela)
        Vector3 h = p.head;
        b.Ellipsoid(h, new Vector3(0.1f, 0.122f, 0.112f), skin, -1f, lon, lat);
        Color dark = new Color(0.07f, 0.05f, 0.05f);
        if (det == 1)
        {
            for (int sd = -1; sd <= 1; sd += 2)
            {
                Vector3 eye = h + fwd * 0.094f + up * 0.02f + right * (sd * 0.037f);
                b.Ellipsoid(eye, new Vector3(0.017f, 0.011f, 0.008f), new Color(0.92f, 0.9f, 0.88f), -1f, 6, 4);          // olho
                b.Sphere(eye + fwd * 0.006f, 0.0075f, dark, 1f, -1f, 6, 4);                                                 // pupila
                b.Sphere(h + right * (sd * 0.1f) + up * 0.005f, 0.024f, skin * 0.9f, 1.3f, -1f, 6, 4);                      // orelhas
                b.Ellipsoid(h + fwd * 0.098f + up * 0.05f + right * (sd * 0.04f), new Vector3(0.025f, 0.006f, 0.008f), st.hair * 0.8f, -1f, 6, 3);   // sobrancelhas
                if (st.glasses)
                    b.Ellipsoid(eye + fwd * 0.012f, new Vector3(0.026f, 0.019f, 0.006f), new Color(0.05f, 0.05f, 0.06f), -1f, 8, 4);   // óculos escuros
            }
            if (st.glasses) b.Cyl(h + fwd * 0.106f + up * 0.025f + right * -0.012f, h + fwd * 0.106f + up * 0.025f + right * 0.012f, 0.006f, 0.006f, dark, 4);
            b.Ellipsoid(h + fwd * 0.112f - up * 0.012f, new Vector3(0.016f, 0.024f, 0.02f), skin * 0.95f, -1f, 6, 4);           // nariz
            b.Ellipsoid(h + fwd * 0.1f - up * 0.058f, new Vector3(0.028f, 0.008f, 0.01f), new Color(0.35f, 0.12f, 0.12f), -1f, 6, 3);   // boca
        }
        b.Ellipsoid(h + fwd * 0.045f - up * 0.068f, new Vector3(0.07f, 0.05f, 0.07f), skin, -1f, lon - 2, lat - 2);   // queixo e mandíbula
        if (st.beard)   // barba curta acompanhando a mandíbula + bigode
        {
            Color bc = st.hair * 0.75f; bc.a = 1f;
            b.Ellipsoid(h + fwd * 0.05f - up * 0.09f, new Vector3(0.078f, 0.04f, 0.068f), bc, -1f, lon - 2, lat - 2);
            if (det == 1) b.Ellipsoid(h + fwd * 0.105f - up * 0.045f, new Vector3(0.032f, 0.008f, 0.01f), bc, -1f, 6, 3);
        }

        Vector3 hairBack = fwd * -0.012f + up * 0.012f;
        b.UseCut = true; b.CutFwd = fwd; b.CutUp = up;
        switch (st.hairStyle)
        {
            case 0:
                b.Ellipsoid(h + hairBack, new Vector3(0.108f, 0.13f, 0.12f), st.hair, 0.12f, lon, lat);
                if (det == 1)   // mechas espetadas
                    for (int k = 0; k < 6; k++)
                    {
                        float a = k * 1.05f;
                        Vector3 o = right * (Mathf.Cos(a) * 0.05f) + fwd * (Mathf.Sin(a) * 0.045f);
                        b.Cyl(h + up * 0.105f + o, h + up * 0.155f + o * 1.25f + fwd * 0.02f, 0.03f, 0.004f, st.hair, 5);
                    }
                break;
            case 1:
            {
                b.Ellipsoid(h + hairBack, new Vector3(0.11f, 0.132f, 0.122f), st.hair, -0.15f, lon, lat);
                // cabelo comprido em duas partes, a ponta atrasada no movimento (balança)
                Vector3 root = h + fwd * -0.055f, mid = root - up * 0.16f + p.hairSwing * 0.4f, tip = root - up * 0.31f + p.hairSwing;
                b.Cyl(root, mid, 0.105f, 0.098f, st.hair, cs, 1.05f, 0.6f, false);
                b.Cyl(mid, tip, 0.098f, 0.075f, st.hair, cs, 1.05f, 0.6f, true);
                break;
            }
            case 2:
                b.Ellipsoid(h + up * 0.015f, new Vector3(0.11f, 0.12f, 0.12f), st.accent, 0.28f, lon, lat);
                b.UseCut = false;
                b.Ellipsoid(h + fwd * 0.115f + up * 0.06f, new Vector3(0.085f, 0.012f, 0.075f), st.accent, -1f, lon - 2, lat - 3);
                break;
            case 3: b.Ellipsoid(h + up * 0.045f + fwd * -0.015f, new Vector3(0.15f, 0.15f, 0.15f), st.hair, -0.05f, lon, lat); break;
            case 4:
                b.Ellipsoid(h + hairBack, new Vector3(0.108f, 0.13f, 0.12f), st.hair, 0.0f, lon, lat);
                b.Sphere(h + fwd * -0.1f + up * 0.07f + p.hairSwing * 0.3f, 0.052f, st.hair, 1f, -1f, lon - 2, lat - 2);
                break;
            case 6:
                b.Ellipsoid(h + up * 0.02f, new Vector3(0.112f, 0.13f, 0.12f), st.accent, 0.2f, lon, lat);        // gorro
                b.Sphere(h + up * 0.15f, 0.03f, st.accent * 1.1f, 1f, -1f, 6, 4);                                 // pompom
                break;
            default: b.Ellipsoid(h + hairBack * 0.5f, new Vector3(0.103f, 0.126f, 0.115f), st.hair, 0.35f, lon, lat); break;
        }
        b.UseCut = false;
    }

    // ---------- variedade de pessoas e cache das animações ----------
    const int CrowdStyles = 20, CrowdFrames = 12;
    static Mesh[,,,] crowdMeshes;          // [estilo, 0 calma / 1 animada / 2 refrão, quadro, 0 longe / 1 perto]
    static PersonStyle[] crowdStyles;
    static int[] styleCalmAnim, styleHypeAnim;

    void EnsureCrowdMeshes()
    {
        if (crowdMeshes != null) return;
        var rng = new System.Random(11);
        System.Func<float> R = () => (float)rng.NextDouble();
        Color[] shirts =
        {
            new Color(0.85f, 0.15f, 0.15f), new Color(0.12f, 0.12f, 0.14f), new Color(0.95f, 0.95f, 0.95f), new Color(0.15f, 0.55f, 0.25f),
            new Color(0.95f, 0.8f, 0.1f), new Color(0.15f, 0.35f, 0.8f), new Color(0.55f, 0.2f, 0.65f), new Color(1f, 0.5f, 0.1f),
            new Color(0.2f, 0.7f, 0.75f), new Color(0.4f, 0.4f, 0.45f), new Color(0.9f, 0.45f, 0.6f), new Color(0.3f, 0.5f, 0.2f)
        };
        Color[] jackets = { new Color(0.1f, 0.1f, 0.11f), new Color(0.25f, 0.35f, 0.55f), new Color(0.45f, 0.3f, 0.18f), new Color(0.55f, 0.12f, 0.12f), new Color(0.3f, 0.32f, 0.3f) };
        Color[] skins = { new Color(0.98f, 0.82f, 0.68f), new Color(0.87f, 0.66f, 0.5f), new Color(0.72f, 0.5f, 0.35f), new Color(0.5f, 0.33f, 0.22f), new Color(0.34f, 0.22f, 0.15f) };
        Color[] hairs = { new Color(0.07f, 0.05f, 0.04f), new Color(0.22f, 0.13f, 0.07f), new Color(0.5f, 0.32f, 0.15f), new Color(0.85f, 0.7f, 0.4f), new Color(0.55f, 0.14f, 0.1f) };
        Color[] pantsC = { new Color(0.13f, 0.2f, 0.38f), new Color(0.1f, 0.1f, 0.12f), new Color(0.3f, 0.3f, 0.32f), new Color(0.38f, 0.28f, 0.17f), new Color(0.2f, 0.28f, 0.45f) };
        Color[] shoesC = { new Color(0.95f, 0.95f, 0.95f), new Color(0.1f, 0.1f, 0.1f), new Color(0.6f, 0.15f, 0.12f), new Color(0.35f, 0.25f, 0.18f) };
        int[] hypeCycle = { 2, 5, 3, 4, 6, 7, 2, 5, 4, 3, 6, 2, 5, 7, 4, 3, 2, 5, 6, 4 };
        int[] calmCycle = { 0, 1, 8, 0, 1, 8, 1, 0, 8, 1, 0, 1, 8, 0, 1, 8, 0, 1, 0, 8 };

        crowdStyles = new PersonStyle[CrowdStyles];
        styleCalmAnim = new int[CrowdStyles];
        styleHypeAnim = new int[CrowdStyles];
        crowdMeshes = new Mesh[CrowdStyles, 3, CrowdFrames, 2];
        for (int k = 0; k < CrowdStyles; k++)
        {
            var st = new PersonStyle();
            st.female = R() < 0.45f;
            st.hairStyle = st.female ? new[] { 1, 1, 4, 3, 1, 6 }[(int)(R() * 6) % 6] : new[] { 0, 2, 3, 5, 0, 2, 6, 1 }[(int)(R() * 8) % 8];
            st.shirt = shirts[k % shirts.Length];
            st.skin = skins[(int)(R() * skins.Length) % skins.Length];
            st.hair = hairs[(int)(R() * hairs.Length) % hairs.Length];
            st.pants = pantsC[(int)(R() * pantsC.Length) % pantsC.Length];
            st.shoes = shoesC[(int)(R() * shoesC.Length) % shoesC.Length];
            st.accent = shirts[(k * 5 + 3) % shirts.Length];
            st.jacket = jackets[(int)(R() * jackets.Length) % jackets.Length];
            st.sleeves = R() < 0.2f ? 0 : (R() < 0.8f ? 1 : 2);
            st.outfit = st.female && R() < 0.25f ? 2 : (R() < 0.25f ? 1 : 0);
            st.shorts = st.outfit != 2 && R() < 0.25f;
            st.print = R() < 0.55f;
            st.glasses = R() < 0.2f;
            st.beard = !st.female && R() < 0.35f;
            st.girth = R() < 0.25f ? 1.18f : (R() < 0.3f ? 0.9f : 1f);
            crowdStyles[k] = st;
            styleCalmAnim[k] = calmCycle[k];
            styleHypeAnim[k] = hypeCycle[k];
            for (int slot = 0; slot < 3; slot++)
                for (int f = 0; f < CrowdFrames; f++)
                    for (int lod = 0; lod < 2; lod++)
                    {
                        var b = new PersonBuilder();
                        b.View = new Vector3(0f, lod == 0 ? -0.35f : -0.65f, 1f).normalized;
                        if (lod == 1) b.Dim = 0.78f;   // os de perto ficam um pouco na sombra pra não roubar a atenção das notas
                        int anim = slot == 0 ? styleCalmAnim[k] : slot == 1 ? styleHypeAnim[k] : 9;
                        BuildBody(b, st, CrowdPose(anim, f / (float)CrowdFrames, st.female), lod);
                        crowdMeshes[k, slot, f, lod] = b.Build();
                    }
        }
    }

    void BuildCrowd3D(Transform stage)
    {
        crowdMat = Mat(Texture2D.whiteTexture, Color.white, QCrowd);
        EnsureCrowdMeshes();
        var rng = new System.Random(5);
        System.Func<float> R = () => (float)rng.NextDouble();

        Transform root = new GameObject("Plateia3D").transform;
        root.SetParent(stage, false);
        lighterMat = Mat(glowTex, new Color(1f, 0.75f, 0.3f, 0.95f), QCrowd + 1);
        phoneMat = Mat(glowTex, new Color(0.75f, 0.85f, 1f, 0.95f), QCrowd + 1);
        foreach (CrowdSpot sp in CrowdLayout())
        {
            if (R() > crowdAmount) continue;
            int style = sp.variant % CrowdStyles, lod = sp.bucket == 0 ? 0 : 1;
            var go = new GameObject("Pessoa");
            go.transform.SetParent(root, false);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = crowdMeshes[style, 0, 0, lod];
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = crowdMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            go.transform.position = sp.pos;
            // roda punk: quem está perto do centro da roda entra nela quando a sequência passa de 100
            Vector3 dm = sp.pos - MoshCenter; dm.y = 0f;
            bool mosh = dm.magnitude < 3.0f;
            // cartaz: algumas pessoas (não espelhadas, senão o texto fica ao contrário)
            bool hasSign = !mosh && styleHypeAnim[style] != 4 && R() < 0.05f;
            bool mirror = !hasSign && R() < 0.5f;
            go.transform.localScale = new Vector3(mirror ? -sp.scale : sp.scale, sp.scale, sp.scale);   // metade espelhada = mais variedade
            go.transform.rotation = Quaternion.Euler(0f, sp.yaw, 0f);
            Transform sign = hasSign ? MakeSign(go.transform, (int)(R() * 1000f)) : null;
            Transform lighter = null;
            if (styleHypeAnim[style] == 4)   // quem levanta o celular/isqueiro
            {
                GameObject lg = MakeQuad("Isqueiro", R() < 0.5f ? lighterMat : phoneMat, go.transform);
                lg.transform.localPosition = new Vector3(0.3f, 2.14f, -0.16f);
                lg.transform.localScale = new Vector3(0.3f, 0.3f, 1f);
                lg.SetActive(false);
                lighter = lg.transform;
            }
            crowdPeople.Add(new CrowdPerson
            {
                tr = go.transform, mf = mf, style = style, lod = lod, calmAnim = styleCalmAnim[style], hypeAnim = styleHypeAnim[style],
                current = mf.sharedMesh, basePos = sp.pos, offset = R() * 0.12f, threshold = R(), energy = 0.7f + R() * 0.6f,
                swayPhase = R() * 6.28f, lighter = lighter, sign = sign, mosh = mosh, baseYaw = sp.yaw,
                moshAngle = Mathf.Atan2(dm.z, dm.x), moshRadius = Mathf.Clamp(dm.magnitude, 1.4f, 2.9f)
            });
        }
    }

    struct CrowdSpot { public Vector3 pos; public float scale, yaw; public int variant, bucket; }

    // onde fica cada pessoa: fileiras no fundo (depois do fim da pista) e as laterais da pista até perto da câmera.
    // Ninguém fica em cima da pista (|x| < 3.4), e a pista é desenhada por cima da plateia, então as notas nunca são cobertas.
    static List<CrowdSpot> CrowdLayout()
    {
        var list = new List<CrowdSpot>();
        var rng = new System.Random(23);
        System.Func<float> R = () => (float)rng.NextDouble();
        Vector3 camPos = new Vector3(0f, 3.8f, -4.5f);
        System.Action<float, float> add = (x, z) =>
        {
            // deixa livre o espaço dos praticáveis da banda (baixista à esquerda, baterista à direita)
            if (x > -6.5f && x < -3.5f && z > 4.6f && z < 7.4f) return;
            if (x > 3.7f && x < 7.1f && z > 6.6f && z < 9.8f) return;
            if (Mathf.Abs(x) > 3.3f && Mathf.Abs(x) < 4.6f && z > 20f && z < 22.2f) return;   // colunas de fogo
            if (Mathf.Abs(x) > 9.4f && Mathf.Abs(x) < 11.8f && z > 25.2f && z < 26.8f) return;   // caixas de som
            var pos = new Vector3(x, -1.45f + (R() - 0.5f) * 0.08f, z);
            // vira de frente pra câmera (pro palco), com uma variação pequena
            float yaw = Mathf.Atan2(x, z - camPos.z) * Mathf.Rad2Deg + (R() - 0.5f) * 16f;
            float dist = (pos - camPos).magnitude;
            list.Add(new CrowdSpot { pos = pos, scale = 0.9f + R() * 0.22f, yaw = yaw, variant = (int)(R() * 24) % 24, bucket = dist > 14f ? 0 : 1 });
        };

        // fundo
        for (int row = 0; row < 6; row++)
        {
            float z = 24.5f + row * 1.5f, spacing = 0.78f + row * 0.04f;
            for (float x = -30f; x <= 30f; x += spacing)
                add(x + (R() - 0.5f) * spacing * 0.6f, z + (R() - 0.5f) * 0.8f);
        }
        // laterais da pista (até a borda da tela)
        for (float z = -0.5f; z < 24f; z += 1.0f)
        {
            float spacing = 0.8f + z * 0.012f;
            float maxX = 5.2f + (z + 0.5f) * 0.93f;
            for (int side = -1; side <= 1; side += 2)
                for (float x = 3.45f; x <= maxX; x += spacing)
                {
                    float jx = (R() - 0.5f) * spacing * 0.5f;
                    float px = Mathf.Max(3.45f, x + jx);
                    add(side * px, z + (R() - 0.5f) * 0.6f);
                }
        }
        return list;
    }

    // ================== BANDA-INICIO ==================
    // banda no palco: baixista e baterista, de costas pra câmera (tocando pra plateia)
    static readonly Vector3 BassistPos = new Vector3(-5f, 0.6f, 6f), DrummerPos = new Vector3(5.4f, 0.8f, 8.2f);
    static readonly Vector3 BandView = new Vector3(0f, -0.45f, -1f);   // câmera vista do espaço deles (estão virados de costas)
    const int BandFrames = 12;
    static Mesh[] bassistFrames, drummerFrames;

    // baixista em pé: palheta duas vezes por batida, cabeça balançando, joelhos no ritmo
    Mesh BuildBassist(float ph)
    {
        var b = new PersonBuilder { View = BandView.normalized };
        float tau = Mathf.PI * 2f;
        float nod = 0.5f + 0.5f * Mathf.Cos(tau * ph);
        var st = new PersonStyle
        {
            shirt = new Color(0.92f, 0.92f, 0.9f), skin = new Color(0.82f, 0.62f, 0.47f), hair = new Color(0.08f, 0.06f, 0.05f),
            pants = new Color(0.12f, 0.16f, 0.3f), shoes = new Color(0.1f, 0.1f, 0.1f), accent = new Color(0.8f, 0.1f, 0.1f),
            hairStyle = 1, sleeves = 1, female = false, shorts = false, print = true
        };
        Pose p = BasePose(false, 0.22f * nod, 0.025f * Mathf.Sin(tau * ph), 22f * nod);
        p.headRoll = 6f * Mathf.Sin(tau * ph);
        p.hairSwing = new Vector3(-0.05f * Mathf.Sin(tau * ph), 0.1f * (0.5f - nod), -0.16f * (1f - nod));   // cabelo chicoteando no bate-cabeça
        float drop = 0.22f * nod * 0.14f;
        float strum = Mathf.Sin(2f * tau * ph);
        SetArms(ref p, new Vector3(0.6f + 0.02f * Mathf.Sin(tau * ph), 1.27f - drop, -0.21f), new Vector3(0.3f, -1f, 0f),
                       new Vector3(-0.1f, 0.97f - drop + 0.07f * strum, -0.28f), new Vector3(-1f, -0.4f, 0.3f));
        BuildBody(b, st, p, 1);
        // contrabaixo na frente do corpo (-z), braço do instrumento pro lado esquerdo dele (+x)
        Color bassBody = new Color(0.75f, 0.12f, 0.1f), wood = new Color(0.45f, 0.28f, 0.15f), metal = new Color(0.8f, 0.8f, 0.85f);
        Vector3 o = new Vector3(0f, -drop, 0f);
        b.Cyl(new Vector3(-0.06f, 0.95f, -0.21f) + o, new Vector3(-0.06f, 0.95f, -0.14f) + o, 0.21f, 0.21f, bassBody, 14, 1.25f, 1f);
        b.Cyl(new Vector3(0.12f, 1.0f, -0.18f) + o, new Vector3(0.82f, 1.36f, -0.18f) + o, 0.03f, 0.027f, wood, 6);
        b.Box(new Vector3(0.8f, 1.31f, -0.21f) + o, new Vector3(0.97f, 1.43f, -0.15f) + o, wood);
        b.Box(new Vector3(-0.15f, 0.9f, -0.25f) + o, new Vector3(0.0f, 0.97f, -0.22f) + o, metal);
        b.Cyl(new Vector3(-0.12f, 1.08f, 0.02f) + o, new Vector3(0.21f, 1.43f, 0.02f) + o, 0.022f, 0.022f, new Color(0.2f, 0.12f, 0.08f), 5);   // correia
        return b.Build();
    }

    // baterista sentado: mão direita no surdo duas vezes por batida, esquerda na caixa no contratempo, bumbo na batida
    Mesh BuildDrummer(float ph)
    {
        var b = new PersonBuilder { View = BandView.normalized };
        float tau = Mathf.PI * 2f;
        var st = new PersonStyle
        {
            shirt = new Color(0.7f, 0.12f, 0.12f), skin = new Color(0.52f, 0.36f, 0.25f), hair = new Color(0.06f, 0.05f, 0.04f),
            pants = new Color(0.1f, 0.1f, 0.12f), shoes = new Color(0.9f, 0.9f, 0.9f), accent = Color.white,
            hairStyle = 3, sleeves = 0, female = false, shorts = false, print = false
        };
        float nod = 0.5f + 0.5f * Mathf.Cos(tau * ph);
        var p = new Pose();
        p.pelvis = new Vector3(0f, 0.6f, 0.05f);
        p.chest = new Vector3(0f, 1.03f - 0.02f * nod, -0.06f - 0.03f * nod);
        p.neckTop = p.chest + new Vector3(0f, 0.12f, -0.01f);
        p.headPitch = 6f + 18f * nod;
        p.headRoll = 5f * Mathf.Sin(tau * ph);
        float pr = p.headPitch * Mathf.Deg2Rad;
        p.head = p.neckTop + new Vector3(0f, 0.11f * Mathf.Cos(pr), -0.11f * Mathf.Sin(pr));
        p.shL = p.chest + new Vector3(0.2f, 0.02f, 0f); p.shR = p.chest + new Vector3(-0.2f, 0.02f, 0f);
        p.hipL = p.pelvis + new Vector3(0.1f, -0.03f, 0f); p.hipR = p.pelvis + new Vector3(-0.1f, -0.03f, 0f);
        float kick = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(tau * ph)), 6f);
        p.knL = new Vector3(0.17f, 0.6f, -0.42f); p.ftL = new Vector3(0.18f, 0.06f, -0.5f);
        p.knR = new Vector3(-0.17f, 0.62f + 0.04f * (1f - kick), -0.42f); p.ftR = new Vector3(-0.18f, 0.06f + 0.06f * (1f - kick), -0.52f);
        float hitR = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(2f * tau * ph)), 4f);
        float hitL = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(tau * (ph - 0.5f))), 6f);
        Vector3 hR = new Vector3(-0.38f, 0.74f + 0.3f * (1f - hitR), -0.36f), hL = new Vector3(0.24f, 0.86f + 0.3f * (1f - hitL), -0.36f);
        SetArms(ref p, hL, new Vector3(1f, -0.5f, 0.3f), hR, new Vector3(-1f, -0.5f, 0.3f));
        BuildBody(b, st, p, 1);
        // baquetas
        Color stick = new Color(0.85f, 0.75f, 0.55f);
        b.Cyl(p.haR, p.haR + new Vector3(0.03f, 0.26f * (1f - hitR) - 0.06f * hitR, -0.33f * hitR - 0.12f * (1f - hitR)), 0.012f, 0.009f, stick, 5);
        b.Cyl(p.haL, p.haL + new Vector3(-0.03f, 0.26f * (1f - hitL) - 0.06f * hitL, -0.33f * hitL - 0.12f * (1f - hitL)), 0.012f, 0.009f, stick, 5);
        // banquinho e bateria (na frente dele, -z)
        Color shell = new Color(0.1f, 0.2f, 0.55f), headC = new Color(0.92f, 0.9f, 0.85f), chrome = new Color(0.72f, 0.72f, 0.78f), brass = new Color(0.88f, 0.68f, 0.22f);
        b.Cyl(new Vector3(0f, 0f, 0.05f), new Vector3(0f, 0.5f, 0.05f), 0.03f, 0.03f, chrome, 6);
        b.Cyl(new Vector3(0f, 0.48f, 0.05f), new Vector3(0f, 0.55f, 0.05f), 0.2f, 0.2f, new Color(0.1f, 0.1f, 0.1f), 10);
        b.Cyl(new Vector3(0f, 0.3f, -0.62f), new Vector3(0f, 0.3f, -0.95f), 0.3f, 0.3f, shell, 16);
        b.Cyl(new Vector3(0f, 0.3f, -0.95f), new Vector3(0f, 0.3f, -0.97f), 0.28f, 0.28f, headC, 16);
        b.Cyl(new Vector3(0.28f, 0.62f, -0.44f), new Vector3(0.28f, 0.77f, -0.44f), 0.17f, 0.17f, chrome, 12);
        b.Cyl(new Vector3(-0.17f, 0.78f, -0.68f), new Vector3(-0.17f, 0.94f, -0.62f), 0.14f, 0.14f, shell, 12);
        b.Cyl(new Vector3(0.15f, 0.78f, -0.68f), new Vector3(0.15f, 0.94f, -0.62f), 0.14f, 0.14f, shell, 12);
        b.Cyl(new Vector3(-0.42f, 0.05f, -0.4f), new Vector3(-0.42f, 0.6f, -0.4f), 0.2f, 0.2f, shell, 12);
        float wob = 0.03f * hitR;
        foreach (var cy in new[] { new Vector3(0.55f, 1.35f, -0.62f), new Vector3(-0.58f, 1.45f, -0.7f), new Vector3(0.52f, 0.98f, -0.28f) })
        {
            b.Cyl(new Vector3(cy.x, 0f, cy.z), cy, 0.012f, 0.012f, chrome, 5);
            b.Cyl(cy, cy + new Vector3(0f, 0.012f + wob, 0f), 0.27f, 0.27f, brass, 16);
        }
        return b.Build();
    }

    Mesh BuildRiser(Vector3 center, float w, float d, float top, Color edge)
    {
        var b = new PersonBuilder();
        Color body = new Color(0.08f, 0.08f, 0.1f), plate = new Color(0.28f, 0.27f, 0.3f);
        b.Box(new Vector3(center.x - w / 2f, -1.5f, center.z - d / 2f), new Vector3(center.x + w / 2f, top - 0.05f, center.z + d / 2f), body);
        b.Box(new Vector3(center.x - w / 2f - 0.05f, top - 0.05f, center.z - d / 2f - 0.05f), new Vector3(center.x + w / 2f + 0.05f, top, center.z + d / 2f + 0.05f), plate);
        b.Box(new Vector3(center.x - w / 2f, top - 0.06f, center.z - d / 2f - 0.01f), new Vector3(center.x + w / 2f, top, center.z - d / 2f + 0.03f), edge);   // fita de luz na borda
        return b.Build();
    }
    // ================== BANDA-FIM ==================

    // ---------- banda: montagem e animação ----------
    Transform bassistTr, drummerTr;
    MeshFilter bassistMF, drummerMF;
    Material bandMat;
    Renderer[] bandGlows;

    void BuildBand(Transform stage)
    {
        bandMat = Mat(Texture2D.whiteTexture, Color.white, QCrowd);
        Transform root = new GameObject("Banda").transform;
        root.SetParent(stage, false);
        System.Func<string, Mesh, Vector3, float, MeshFilter> place = (nm, mesh, pos, yaw) =>
        {
            var go = new GameObject(nm);
            go.transform.SetParent(root, false);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = bandMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            return mf;
        };
        Color edge = new Color(0.95f, 0.85f, 0.6f);
        place("Praticavel Baixo", BuildRiser(BassistPos, 2.4f, 2.2f, BassistPos.y, edge), Vector3.zero, 0f);
        place("Praticavel Bateria", BuildRiser(DrummerPos, 2.8f, 2.6f, DrummerPos.y, edge), Vector3.zero, 0f);
        // luz de contra (brilho atrás) e canhão de luz de cima em cada músico
        bandGlows = new Renderer[2];
        Vector3[] spots = { BassistPos, DrummerPos };
        for (int i = 0; i < 2; i++)
        {
            GameObject g = MakeQuad("LuzContra", Mat(glowTex, new Color(1f, 0.85f, 0.6f, 0.55f), QLights), root);
            g.transform.position = spots[i] + new Vector3(0f, 1.1f, 0.8f);
            g.transform.localScale = new Vector3(3.6f, 3.6f, 1f);
            bandGlows[i] = g.GetComponent<Renderer>();
            GameObject beam = MakeQuad("Canhao", Mat(BeamTex(), new Color(1f, 0.92f, 0.75f, 0.22f), QLights), root);
            beam.transform.position = spots[i] + new Vector3(0f, 3.4f, 0.3f);
            beam.transform.localScale = new Vector3(2.4f, 6.5f, 1f);
        }
        if (bassistFrames == null)
        {
            bassistFrames = new Mesh[BandFrames];
            drummerFrames = new Mesh[BandFrames];
            for (int f = 0; f < BandFrames; f++)
            {
                bassistFrames[f] = BuildBassist(f / (float)BandFrames);
                drummerFrames[f] = BuildDrummer(f / (float)BandFrames);
            }
        }
        bassistMF = place("Baixista", bassistFrames[0], BassistPos, 200f);
        drummerMF = place("Baterista", drummerFrames[0], DrummerPos, 165f);
        bassistTr = bassistMF.transform;
        drummerTr = drummerMF.transform;
    }

    void UpdateBand(Color tint)
    {
        if (bassistTr == null) return;
        Color bt = tint * 1.15f; bt.a = 1f;
        bandMat.color = bt;
        if (bandGlows != null)
            foreach (Renderer g in bandGlows)
            {
                Color gc = Color.Lerp(new Color(1f, 0.85f, 0.6f), tint, 0.4f);
                gc.a = 0.4f + 0.35f * beatPulse;
                g.material.color = gc;
            }
        // quadro da animação acompanhando a batida
        int f = Mathf.Clamp((int)(BeatPhase * BandFrames), 0, BandFrames - 1);
        if (bassistMF.sharedMesh != bassistFrames[f]) bassistMF.sharedMesh = bassistFrames[f];
        if (drummerMF.sharedMesh != drummerFrames[f]) drummerMF.sharedMesh = drummerFrames[f];
        float t = Time.time;
        bassistTr.rotation = Quaternion.Euler(0f, 200f + Mathf.Sin(t * 0.9f) * 10f, Mathf.Sin(t * 1.3f) * 2f);   // vira de leve pros lados
    }

    // =================================================================
    //  cartazes na plateia e roda punk
    // =================================================================
    static readonly Vector3 MoshCenter = new Vector3(-10.5f, 0f, 15f);
    readonly List<TextMesh> signTexts = new List<TextMesh>();
    readonly List<int> signSeeds = new List<int>();
    static readonly Color[] SignColors = { new Color(1f, 1f, 0.95f), new Color(1f, 0.92f, 0.3f), new Color(1f, 0.6f, 0.75f), new Color(0.6f, 0.9f, 1f), new Color(0.7f, 1f, 0.6f) };

    Transform MakeSign(Transform person, int seed)
    {
        var root = new GameObject("Cartaz").transform;
        root.SetParent(person, false);
        root.localPosition = new Vector3(0f, 1.7f, -0.14f);
        // cabo e placa
        GameObject stick = MakeQuad("Cabo", Mat(Texture2D.whiteTexture, new Color(0.55f, 0.4f, 0.25f), QCrowd + 1), root);
        stick.transform.localPosition = new Vector3(0f, 0.25f, 0.01f);
        stick.transform.localScale = new Vector3(0.035f, 0.5f, 1f);
        GameObject board = MakeQuad("Placa", Mat(Texture2D.whiteTexture, SignColors[seed % SignColors.Length], QCrowd + 1), root);
        board.transform.localPosition = new Vector3(0f, 0.62f, 0f);
        board.transform.localScale = new Vector3(1.05f, 0.5f, 1f);
        var go = new GameObject("Frase");
        go.transform.SetParent(root, false);
        go.transform.localPosition = new Vector3(0f, 0.62f, -0.01f);
        var tm = go.AddComponent<TextMesh>();
        Font f = uiFont != null ? uiFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        tm.font = f;
        tm.fontSize = 60;
        tm.anchor = TextAnchor.MiddleCenter;
        tm.alignment = TextAlignment.Center;
        tm.color = new Color(0.08f, 0.06f, 0.1f);
        if (f != null) go.GetComponent<MeshRenderer>().sharedMaterial = f.material;
        signTexts.Add(tm);
        signSeeds.Add(seed);
        FitLedText(tm, "ROCK IN BRAZIL", 0.2f, 0.95f);
        root.gameObject.SetActive(false);
        return root;
    }

    // frases dos cartazes conforme a música (região e artista)
    void SetupSigns()
    {
        string[] general = { "TOCA RAUL!", "ROCK IN BRAZIL", "BIS! BIS!", "MAIS UMA!", "VAI BRASIL!" };
        string[][] regional =
        {
            new[] { "PARÁ NO ROCK!", "EU AMO O NORTE", "AMAZÔNIA!" },
            new[] { "EU AMO FORRÓ", "ARRETADO!", "OXENTE!" },
            new[] { "BRASÍLIA ROCK!", "CERRADO!", "CAPITAL DO ROCK" },
            new[] { "ALÔ RIO!", "SAMPA!", "SUDESTE!" },
            new[] { "BAH, TCHÊ!", "EU AMO O SUL", "PARANÁ!" }
        };
        string[] intl = { "MOSH!", "HEADBANG!", "PLAY IT LOUD!" };
        int r = fichaRegion;
        for (int i = 0; i < signTexts.Count; i++)
        {
            int sd = signSeeds[i];
            string txt;
            int kind = sd % 3;
            if (kind == 0 && !string.IsNullOrEmpty(songArtist) && !inMenu) txt = songArtist.ToUpperInvariant();
            else if (kind == 1 && !inMenu) txt = r >= 0 ? regional[r][sd / 3 % regional[r].Length] : intl[sd / 3 % intl.Length];
            else txt = general[sd / 3 % general.Length];
            FitLedText(signTexts[i], txt, 0.2f, 0.95f);
        }
    }

    void UpdateSignsAndMosh(CrowdPerson p, bool playing, float dt)
    {
        // cartaz sobe quando a pessoa anima
        if (p.sign != null)
        {
            bool show = crowdExcite > p.threshold * 0.6f + 0.3f;
            if (p.sign.gameObject.activeSelf != show) p.sign.gameObject.SetActive(show);
            if (show)
            {
                float bob = Mathf.Sin(Time.time * 3f + p.swayPhase) * 0.06f + beatPulse * 0.05f;
                p.sign.localPosition = new Vector3(0f, 1.72f + bob, -0.14f);
                p.sign.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 1.7f + p.swayPhase) * 8f);
            }
        }
        // roda punk: corre em círculo em volta do centro
        if (p.mosh && moshAmount > 0.001f)
        {
            p.moshAngle += dt * 1.7f * moshAmount;
            Vector3 circle = MoshCenter + new Vector3(Mathf.Cos(p.moshAngle), 0f, Mathf.Sin(p.moshAngle)) * p.moshRadius;
            circle.y = p.basePos.y;
            float k = Mathf.SmoothStep(0f, 1f, moshAmount);
            Vector3 pos = Vector3.Lerp(p.basePos, circle, k);
            p.tr.position = new Vector3(pos.x, p.tr.position.y, pos.z);
            Vector3 dir = new Vector3(-Mathf.Sin(p.moshAngle), 0f, Mathf.Cos(p.moshAngle));     // sentido do giro
            float runYaw = Mathf.Atan2(-dir.x, -dir.z) * Mathf.Rad2Deg;
            p.tr.rotation = Quaternion.Euler(0f, Mathf.LerpAngle(p.baseYaw, runYaw, k), Mathf.Sin(Time.time * 9f + p.swayPhase) * 6f * k);
        }
        else if (p.mosh) p.tr.rotation = Quaternion.Euler(0f, p.baseYaw, 0f);
    }

    // =================================================================
    //  estrutura de show: treliças, caixas de som e refletores pendurados
    // =================================================================
    readonly List<Renderer> parGlows = new List<Renderer>();

    // treliça quadrada (4 tubos + diagonais em zigue-zague) de a até b
    static void Truss(PersonBuilder b, Vector3 a, Vector3 c, float w, Color col)
    {
        Vector3 axis = (c - a).normalized;
        Vector3 s1 = Mathf.Abs(axis.y) > 0.9f ? Vector3.right : Vector3.up;
        Vector3 s2 = Vector3.Cross(axis, s1).normalized;
        s1 = Vector3.Cross(s2, axis).normalized;
        Vector3[] off = { (s1 + s2) * (w * 0.5f), (s1 - s2) * (w * 0.5f), (s1 * -1f - s2) * (w * 0.5f), (s2 - s1) * (w * 0.5f) };
        foreach (Vector3 o in off) b.Cyl(a + o, c + o, 0.035f, 0.035f, col, 6, 1f, 1f, false);
        float len = (c - a).magnitude;
        int segs = Mathf.Max(1, (int)(len / w));
        for (int i = 0; i < segs; i++)
        {
            Vector3 p0 = a + axis * (len * i / segs), p1 = a + axis * (len * (i + 1) / segs);
            for (int k = 0; k < 4; k++)
            {
                Vector3 o0 = off[k], o1 = off[(k + 1) % 4];
                if (i % 2 == 0) b.Cyl(p0 + o0, p1 + o1, 0.018f, 0.018f, col * 0.9f, 4, 1f, 1f, false);
                else b.Cyl(p0 + o1, p1 + o0, 0.018f, 0.018f, col * 0.9f, 4, 1f, 1f, false);
            }
        }
    }

    void BuildShowStructure(Transform stage)
    {
        Color metal = new Color(0.62f, 0.63f, 0.68f), box = new Color(0.07f, 0.07f, 0.08f), grille = new Color(0.16f, 0.16f, 0.18f), parC = new Color(0.12f, 0.12f, 0.13f);
        var b = new PersonBuilder();
        const float tz = 34f, top = 10.2f, tx = 13f;
        // duas torres e a treliça de cima (no fundo, emoldurando o telão)
        Truss(b, new Vector3(-tx, -1.5f, tz), new Vector3(-tx, top + 0.3f, tz), 0.6f, metal);
        Truss(b, new Vector3(tx, -1.5f, tz), new Vector3(tx, top + 0.3f, tz), 0.6f, metal);
        Truss(b, new Vector3(-tx - 0.3f, top, tz), new Vector3(tx + 0.3f, top, tz), 0.6f, metal);
        // refletores pendurados na treliça de cima
        for (int i = 0; i < 12; i++)
        {
            float x = -11f + i * 2f;
            Vector3 hang = new Vector3(x, top - 0.35f, tz - 0.2f);
            b.Cyl(hang + new Vector3(0f, 0.3f, 0f), hang, 0.02f, 0.02f, parC, 4);                          // gancho
            b.Cyl(hang + new Vector3(0f, 0f, 0.15f), hang + new Vector3(0f, -0.08f, -0.18f), 0.13f, 0.15f, parC, 10);   // corpo do refletor
        }
        // caixas de som "line array" penduradas, curvando pra baixo, dos dois lados
        for (int sd = -1; sd <= 1; sd += 2)
        {
            float x = sd * 10.6f, z = 26f;
            b.Cyl(new Vector3(x, 11f, z), new Vector3(x, 8.9f, z), 0.02f, 0.02f, metal, 4);
            float y = 8.9f;
            for (int k = 0; k < 8; k++)
            {
                float tilt = k * 0.05f;   // cada caixa um pouco mais inclinada (a "banana" do line array)
                Vector3 c0 = new Vector3(x - 0.8f, y - 0.42f, z - 0.35f - tilt), c1 = new Vector3(x + 0.8f, y, z + 0.35f - tilt);
                b.Box(c0, c1, box);
                b.Box(new Vector3(c0.x + 0.08f, c0.y + 0.06f, c0.z - 0.01f), new Vector3(c1.x - 0.08f, c1.y - 0.06f, c0.z + 0.01f), grille);
                y -= 0.46f;
            }
            // subwoofers empilhados no chão
            for (int k = 0; k < 3; k++)
            {
                Vector3 c0 = new Vector3(x - 0.9f, -1.5f + k * 0.75f, z - 0.45f), c1 = new Vector3(x + 0.9f, -1.5f + (k + 1) * 0.75f - 0.04f, z + 0.45f);
                b.Box(c0, c1, box);
                for (int j = -1; j <= 1; j += 2)
                    b.Cyl(new Vector3(x + j * 0.42f, (c0.y + c1.y) * 0.5f, c0.z - 0.005f), new Vector3(x + j * 0.42f, (c0.y + c1.y) * 0.5f, c0.z - 0.02f), 0.3f, 0.3f, grille, 12);
            }
        }
        GameObject go = new GameObject("EstruturaDoShow");
        go.transform.SetParent(stage, false);
        go.AddComponent<MeshFilter>().sharedMesh = b.Build();
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = Mat(Texture2D.whiteTexture, Color.white, QCrowd);
        mr.shadowCastingMode = ShadowCastingMode.Off;
        // brilho das lentes dos refletores
        for (int i = 0; i < 12; i++)
        {
            GameObject g = MakeQuad("LuzRefletor", Mat(glowTex, new Color(1f, 1f, 1f, 0.7f), QCrowd + 1), stage);
            g.transform.position = new Vector3(-11f + i * 2f, top - 0.48f, tz - 0.45f);
            g.transform.localScale = new Vector3(1.1f, 1.1f, 1f);
            parGlows.Add(g.GetComponent<Renderer>());
        }
    }

    // refletores piscando no ritmo, nas cores da região
    void UpdateParLights(bool hot)
    {
        if (parGlows.Count == 0) return;
        Color[] pal = themeIdx >= 0 ? Themes[themeIdx].lights : laneColors;
        for (int i = 0; i < parGlows.Count; i++)
        {
            bool on = ((measureCount + i) % 2 == 0) || hot;
            Color c = starActive ? SPColor : pal[(i + measureCount) % pal.Length];
            c = Color.Lerp(c, Color.white, 0.3f);
            c.a = on ? 0.35f + 0.55f * beatPulse : 0.08f;
            parGlows[i].material.color = c;
        }
    }

    // ---------- anéis do "PERFEITO" ----------
    ParticleSystem[] railFire;
    bool railFireOn;
    Texture2D perfectRingTex;
    readonly List<Transform> perfectRings = new List<Transform>();
    readonly List<float> perfectRingLife = new List<float>();
    const float RingLife = 0.35f;

    void SpawnPerfectRing(int lane)
    {
        for (int i = 0; i < perfectRings.Count; i++)
            if (perfectRingLife[i] <= 0f)
            {
                perfectRingLife[i] = RingLife;
                Transform r = perfectRings[i];
                r.position = new Vector3(LaneX(lane), 0.04f, 0f);
                r.gameObject.SetActive(true);
                Color c = starActive ? SPColor : Color.Lerp(laneColors[lane], Color.white, 0.5f);
                r.GetComponent<Renderer>().material.color = c;
                return;
            }
    }

    void UpdatePerfectRings()
    {
        for (int i = 0; i < perfectRings.Count; i++)
        {
            if (perfectRingLife[i] <= 0f) continue;
            perfectRingLife[i] -= Time.deltaTime;
            Transform r = perfectRings[i];
            float k = 1f - Mathf.Clamp01(perfectRingLife[i] / RingLife);   // 0 -> 1
            float sz = Mathf.Lerp(0.9f, 2.6f, 1f - (1f - k) * (1f - k));
            r.localScale = new Vector3(sz, sz, 1f);
            var mat = r.GetComponent<Renderer>().material;
            Color c = mat.color; c.a = 1f - k; mat.color = c;
            if (perfectRingLife[i] <= 0f) r.gameObject.SetActive(false);
        }
    }

    // =================================================================
    //  estampas típicas de cada região (faixinhas do HUD)
    // =================================================================
    readonly Dictionary<int, Texture2D> motifCache = new Dictionary<int, Texture2D>();
    Texture2D MotifTex(int region)
    {
        if (motifCache.TryGetValue(region, out Texture2D t)) return t;
        const int W = 192, H = 24;
        t = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        Color[] flags = { new Color(0.9f, 0.2f, 0.2f), new Color(1f, 0.85f, 0.1f), new Color(0.2f, 0.5f, 1f), new Color(0.2f, 0.8f, 0.3f), new Color(1f, 0.5f, 0.8f) };
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                Color c = new Color(0, 0, 0, 0);
                int yy = H - 1 - y;   // de cima pra baixo
                switch (region)
                {
                    case 0: // Norte: grafismo marajoara (losangos com contorno)
                    {
                        int cx = x % 24 - 12, cy = y - 12;
                        int d = System.Math.Abs(cx) + System.Math.Abs(cy);
                        if (d == 10 || d == 11 || d == 5 || d == 6) c = new Color(0.95f, 0.75f, 0.45f);
                        else if (d < 4) c = new Color(0.75f, 0.25f, 0.12f);
                        break;
                    }
                    case 1: // Nordeste: bandeirinhas de São João penduradas no cordão
                    {
                        int cx = x % 16;
                        if (yy <= 1) c = new Color(0.45f, 0.3f, 0.2f);
                        else if (yy <= 20)
                        {
                            float half = 6.5f * (1f - (yy - 2) / 18f);   // vai afinando até a ponta
                            if (System.Math.Abs(cx - 7.5f) <= half) c = flags[(x / 16) % flags.Length];
                        }
                        break;
                    }
                    case 2: // Centro-Oeste: flores de ipê (amarelo e rosa)
                    {
                        int cx = x % 20 - 10, cy = y - 12;
                        float d = Mathf.Sqrt(cx * cx + cy * cy);
                        float ang = Mathf.Atan2(cy, cx);
                        float petal = 6f + 2.5f * Mathf.Cos(ang * 5f);
                        if (d < 2.5f) c = new Color(0.55f, 0.3f, 0.1f);
                        else if (d < petal) c = (x / 20) % 2 == 0 ? new Color(1f, 0.85f, 0.15f) : new Color(1f, 0.45f, 0.75f);
                        break;
                    }
                    case 3: // Sudeste: ondas do calçadão de Copacabana
                    {
                        float wave = 12f + 6f * Mathf.Sin(x * 6.2832f / 32f);
                        c = (y > wave - 3f && y < wave + 3f) ? new Color(0.08f, 0.08f, 0.1f) : new Color(0.93f, 0.92f, 0.88f);
                        break;
                    }
                    case 4: // Sul: listras diagonais nas cores do Rio Grande do Sul
                    {
                        int band = ((x + y) / 8) % 3;
                        c = band == 0 ? new Color(0.1f, 0.55f, 0.25f) : band == 1 ? new Color(0.85f, 0.15f, 0.15f) : new Color(1f, 0.85f, 0.1f);
                        break;
                    }
                    default: // internacional: faixa "zebrada" amarela e preta de palco
                    {
                        c = ((x + y) / 6) % 2 == 0 ? new Color(1f, 0.8f, 0.1f) : new Color(0.08f, 0.08f, 0.08f);
                        break;
                    }
                }
                t.SetPixel(x, y, c);
            }
        t.Apply();
        motifCache[region] = t;
        return t;
    }

    // ---------- registro de acertos e erros (pro gráfico do resultado) ----------
    readonly List<Vector2> hitLog = new List<Vector2>();   // x = tempo da nota, y = 1 acertou / 0 errou

    void DrawPerformanceGraph(Rect r, float reveal, float u)
    {
        Panel(r, new Color(0.08f, 0.08f, 0.13f, 0.95f));
        Rect g = new Rect(r.x + 12 * u, r.y + 10 * u, r.width - 24 * u, r.height - 20 * u);
        // linhas de 50% e 100%
        Box(new Rect(g.x, g.y, g.width, 1.5f * u), new Color(1, 1, 1, 0.12f));
        Box(new Rect(g.x, g.y + g.height * 0.5f, g.width, 1.5f * u), new Color(1, 1, 1, 0.08f));
        if (hitLog.Count == 0 || songEnd <= 0f) return;
        const int N = 48;
        var hits = new int[N]; var tot = new int[N];
        float len = Mathf.Max(1f, songEnd);
        foreach (Vector2 h in hitLog)
        {
            int i = Mathf.Clamp((int)(h.x / len * N), 0, N - 1);
            tot[i]++; if (h.y > 0.5f) hits[i]++;
        }
        float[] acc = new float[N];
        float last = 1f;
        for (int i = 0; i < N; i++) { if (tot[i] > 0) last = hits[i] / (float)tot[i]; acc[i] = last; }
        int shown = Mathf.Clamp(Mathf.CeilToInt(N * reveal), 0, N);
        float bwid = g.width / N;
        Vector2 prev = Vector2.zero;
        for (int i = 0; i < shown; i++)
        {
            float a = acc[i];
            Color c = a >= 0.95f ? new Color(0.25f, 0.9f, 0.4f) : a >= 0.75f ? new Color(1f, 0.82f, 0.2f) : new Color(0.95f, 0.3f, 0.3f);
            float hgt = g.height * a;
            Box(new Rect(g.x + i * bwid + 1, g.yMax - hgt, bwid - 2, hgt), new Color(c.r, c.g, c.b, 0.28f));      // área
            if (tot[i] > hits[i]) Box(new Rect(g.x + i * bwid + bwid * 0.3f, g.yMax + 2 * u, bwid * 0.4f, 5 * u), new Color(0.95f, 0.3f, 0.3f));   // marquinha de erro
            Vector2 pt = new Vector2(g.x + (i + 0.5f) * bwid, g.yMax - hgt);
            if (i > 0)
            {
                // linha entre os pontos (um retângulo fino girado)
                Vector2 d = pt - prev;
                float L = Mathf.Sqrt(d.x * d.x + d.y * d.y), ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
                Matrix4x4 old = GUI.matrix;
                GUIUtility.RotateAroundPivot(ang, prev);
                Box(new Rect(prev.x, prev.y - 1.5f * u, L, 3f * u), c);
                GUI.matrix = old;
            }
            prev = pt;
        }
    }

    // =================================================================
    //  tela de carregamento: capa + disco de vinil + curiosidade da região
    // =================================================================
    bool loadingScreen, pendingPlayback;
    float loadingStart;
    const float MinLoading = 2.4f;
    static readonly string[][] RegionTips =
    {
        new[] { "O carimbó, ritmo do Pará, foi reconhecido como Patrimônio Cultural do Brasil em 2014.",
                "A guitarrada paraense mistura guitarra elétrica com o carimbó e ritmos caribenhos.",
                "O Festival de Parintins, no Amazonas, é uma das maiores festas populares do país." },
        new[] { "O forró pé de serra usa só três instrumentos: sanfona, zabumba e triângulo.",
                "Luiz Gonzaga, o Rei do Baião, levou a música do sertão para o Brasil inteiro.",
                "O frevo, de Pernambuco, é Patrimônio Imaterial da Humanidade pela UNESCO." },
        new[] { "Brasília foi o berço do rock dos anos 80: Legião Urbana, Capital Inicial e Plebe Rude.",
                "O sertanejo universitário ganhou força em Goiás e no Mato Grosso do Sul.",
                "A viola caipira tem 10 cordas, agrupadas em 5 pares." },
        new[] { "O samba nasceu no Rio de Janeiro no começo do século XX.",
                "O funk carioca surgiu nos bailes do Rio nos anos 80, influenciado pelo Miami Bass.",
                "O Rock in Rio, criado em 1985, é um dos maiores festivais de música do mundo." },
        new[] { "O chamamé e a vanera animam os bailes gaúchos com acordeão e violão.",
                "Chitãozinho & Xororó, de Astorga (PR), venderam milhões de discos com o sertanejo romântico.",
                "A música do Sul tem forte influência de imigrantes alemães, italianos e poloneses." },
        new[] { "Guitar Hero foi lançado em 2005 e popularizou os jogos de ritmo com guitarra.",
                "O Clone Hero é um jogo gratuito feito pela comunidade, inspirado no Guitar Hero.",
                "Nas notas longas, segure até o fim pra ganhar pontos extras!" }
    };

    void UpdateLoading()
    {
        menuClock += Time.deltaTime;
        UpdateBeat(menuClock);
        UpdateStage(menuClock);
        bool loaded = music == null || music.clip == null || music.clip.loadState == AudioDataLoadState.Loaded || music.clip.loadState == AudioDataLoadState.Failed;
        if (loaded && loadedAt < 0f) loadedAt = Time.time;
        // espera o canhoto do ingresso ser destacado (animação de ~0,5 s depois de carregar)
        if (loaded && Time.time - loadingStart >= MinLoading && Time.time - loadedAt >= 0.5f)
        {
            loadingScreen = false;
            fichaStart = Time.time;
            if (pendingPlayback) { pendingPlayback = false; StartPlayback(); }
        }
    }

    // =================================================================
    //  kit visual das telas de "papel" (ingresso e cartaz da turnê)
    //  Tipografia: Anton (títulos de cartaz) + Barlow Semi Condensed (texto)
    // =================================================================
    Font fontDisplay, fontBody, fontBodyBold;
    bool kitFontsTried;
    Texture2D grainTex;
    static readonly Color InkC = new Color(0.12f, 0.09f, 0.15f);       // tinta
    static readonly Color PaperC = new Color(0.94f, 0.9f, 0.82f);      // papel
    static readonly Color AmberC = new Color(1f, 0.7f, 0.22f);         // luz de palco
    static readonly Color NightC = new Color(0.07f, 0.05f, 0.1f);      // fundo
    static readonly Color TapeC = new Color(0.86f, 0.8f, 0.64f, 0.88f); // fita crepe

    void LoadKitFonts()
    {
        if (kitFontsTried) return;
        kitFontsTried = true;
        if (fontDisplay == null) fontDisplay = Resources.Load<Font>("UI/Anton-Regular");
        if (fontBody == null) fontBody = Resources.Load<Font>("UI/BarlowSemiCondensed-Medium");
        if (fontBodyBold == null) fontBodyBold = Resources.Load<Font>("UI/BarlowSemiCondensed-Bold");
    }

    GUIStyle TStyle(Font f, int size, TextAnchor a, float u, bool wrap = true)
    {
        var s = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(size * u), alignment = a, wordWrap = wrap, fontStyle = FontStyle.Normal };
        s.font = f != null ? f : uiFont;
        return s;
    }

    // texto sem sombra (no papel a sombra suja a leitura)
    void Ink(Rect r, string text, GUIStyle s, Color c)
    {
        SetTextColor(s, c);
        GUI.Label(r, text, s);
    }

    // título que diminui até caber na altura disponível
    GUIStyle FitStyle(Font f, int size, int minSize, string text, float width, float maxHeight, TextAnchor a, float u)
    {
        var s = TStyle(f, size, a, u);
        for (int k = 0; k < 10; k++)
        {
            if (s.CalcHeight(new GUIContent(text), width) <= maxHeight || s.fontSize <= minSize * u) break;
            s.fontSize = Mathf.RoundToInt(s.fontSize * 0.9f);
        }
        return s;
    }

    void MakeGrain()
    {
        if (grainTex != null) return;
        const int S = 128;
        grainTex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat };
        var px = new Color[S * S];
        var rng = new System.Random(11);
        for (int i = 0; i < px.Length; i++)
        {
            float n = (float)rng.NextDouble();
            float fiber = (i % S) % 9 == 0 ? 0.04f : 0f;
            px[i] = n < 0.5f ? new Color(0, 0, 0, (0.5f - n) * 0.16f + fiber) : new Color(1, 1, 1, (n - 0.5f) * 0.12f);
        }
        grainTex.SetPixels(px);
        grainTex.Apply();
    }

    // folha de papel com sombra suave e textura
    void Paper(Rect r, Color paper, float u)
    {
        for (int k = 6; k >= 1; k--)
            Box(new Rect(r.x - k * 2 * u + 6 * u, r.y - k * 2 * u + 12 * u, r.width + k * 4 * u, r.height + k * 4 * u), new Color(0, 0, 0, 0.06f));
        Box(r, paper);
        MakeGrain();
        if (Event.current.type == EventType.Repaint)
        {
            Color old = GUI.color;
            GUI.color = new Color(1, 1, 1, 1);
            GUI.DrawTextureWithTexCoords(r, grainTex, new Rect(0, 0, r.width / 128f, r.height / 128f));
            GUI.color = old;
        }
    }

    // pedaço de fita crepe segurando a foto
    void Tape(Vector2 c, float w, float h, float angle)
    {
        Matrix4x4 old = GUI.matrix;
        GUIUtility.RotateAroundPivot(angle, c);
        Box(new Rect(c.x - w / 2f, c.y - h / 2f, w, h), TapeC);
        Box(new Rect(c.x - w / 2f, c.y - h / 2f, w, h * 0.12f), new Color(1, 1, 1, 0.18f));
        GUI.matrix = old;
    }

    // botão chapado (sem cara de "botão de jogo"); devolve true no clique
    bool FlatButton(Rect r, string label, Color fill, Color text, GUIStyle s)
    {
        bool hover = r.Contains(Event.current.mousePosition);
        Box(r, hover ? Color.Lerp(fill, Color.white, 0.12f) : fill);
        Ink(r, label, s, text);
        return GUI.Button(r, GUIContent.none, GUIStyle.none);
    }

    // fundo: o cenário em duotom (escuro e puxado pra cor da região), passando devagar
    void DrawDuotone(Color region, float dim)
    {
        Texture2D tex = currentSceneryTex;
        Box(new Rect(0, 0, Screen.width, Screen.height), NightC);
        if (tex != null && Event.current.type == EventType.Repaint)
        {
            float aspect = Screen.width / (float)Screen.height;
            float vis = Mathf.Clamp01(tex.height * aspect / tex.width);
            float pan = (Mathf.Sin(Time.time * 0.05f) * 0.5f + 0.5f) * (1f - vis);
            Color old = GUI.color;
            Color tint = Color.Lerp(new Color(0.42f, 0.36f, 0.52f), region, 0.35f) * (1f - dim);
            tint.a = 1f;
            GUI.color = tint;
            GUI.DrawTextureWithTexCoords(new Rect(0, 0, Screen.width, Screen.height), tex, new Rect(pan, 0f, vis, 1f));
            GUI.color = old;
        }
        // escurece mais embaixo, onde ficam os textos
        for (int k = 0; k < 10; k++)
            Box(new Rect(0, Screen.height * (0.5f + k * 0.05f), Screen.width, Screen.height * 0.05f + 1), new Color(NightC.r, NightC.g, NightC.b, 0.05f + k * 0.05f));
    }

    // fundo: o cenário da música passando devagar (efeito "Ken Burns")
    void DrawBackdrop(float dim, float speed)
    {
        Texture2D tex = currentSceneryTex;
        Box(new Rect(0, 0, Screen.width, Screen.height), new Color(0.02f, 0.02f, 0.05f, 1f));
        if (tex != null && Event.current.type == EventType.Repaint)
        {
            float aspect = Screen.width / (float)Screen.height;
            float vis = Mathf.Clamp01(tex.height * aspect / tex.width);
            float pan = (Mathf.Sin(Time.time * speed) * 0.5f + 0.5f) * (1f - vis);
            GUI.DrawTextureWithTexCoords(new Rect(0, 0, Screen.width, Screen.height), tex, new Rect(pan, 0f, vis, 1f));
        }
        Box(new Rect(0, 0, Screen.width, Screen.height), new Color(0.01f, 0.01f, 0.03f, dim));
        // vinheta: escurece em cima e embaixo
        for (int k = 0; k < 12; k++)
        {
            float a = 0.5f * (1f - k / 12f);
            Box(new Rect(0, k * Screen.height * 0.02f, Screen.width, Screen.height * 0.02f + 1), new Color(0, 0, 0, a));
            Box(new Rect(0, Screen.height - (k + 1) * Screen.height * 0.025f, Screen.width, Screen.height * 0.025f + 1), new Color(0, 0, 0, a * 1.2f));
        }
    }

    // ---------- tela de carregamento: o ingresso do show ----------
    // O ingresso sobe, os furos do picote acendem conforme carrega e, no fim, o canhoto é destacado.
    Texture2D vinylTex, discTex, sheenTex;
    float loadedAt = -1f;
    static readonly string[] LoadingMsgs = { "Afinando as guitarras…", "Ligando os amplificadores…", "Passando o som…", "Chamando a plateia…", "Acendendo as luzes…" };

    void MakeLoadingTextures()
    {
        if (discTex == null) discTex = CircleTex(256, (r, y) => Color.white);
    }

    void DrawLoading(float u0)
    {
        float u = Mathf.Min(u0, Screen.width / 1920f);
        LoadKitFonts();
        MakeLoadingTextures();
        float t = Time.time - loadingStart;
        Color rc = fichaRegion >= 0 ? RegionColors[fichaRegion] : AmberC;
        DrawDuotone(rc, 0.5f);

        bool loaded = music == null || music.clip == null || music.clip.loadState == AudioDataLoadState.Loaded;
        float prog = Mathf.Clamp01(t / (MinLoading - 0.5f)) * (loaded ? 1f : 0.85f);
        float enter = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t * 2.2f));
        float tearStart = Mathf.Max(MinLoading - 0.5f, loadedAt >= 0f ? loadedAt - loadingStart : 999f);
        float tear = Mathf.Clamp01((t - tearStart) / 0.45f);

        // ---------- o ingresso ----------
        float tw = Mathf.Min(1180 * u, Screen.width - 80 * u), th = 420 * u, stubW = 250 * u;
        Rect tk = new Rect((Screen.width - tw) / 2f, Screen.height * 0.43f - th / 2f + (1f - enter) * 90 * u, tw, th);
        Matrix4x4 old = GUI.matrix;
        GUIUtility.RotateAroundPivot(-2f, tk.center);
        Color ink = InkC; ink.a = enter;
        Color paper = PaperC; paper.a = enter;

        // parte principal
        Rect main = new Rect(tk.x, tk.y, tw - stubW, th);
        Paper(main, paper, u);
        Box(new Rect(main.x, main.y, 14 * u, th), new Color(rc.r, rc.g, rc.b, enter));
        float art = 300 * u;
        Rect ar = new Rect(main.x + 54 * u, main.y + (th - art) / 2f, art, art);
        Box(new Rect(ar.x - 3 * u, ar.y - 3 * u, art + 6 * u, art + 6 * u), ink);
        if (albumArt != null) Tex(ar, albumArt, new Color(1, 1, 1, enter));
        float cx = ar.xMax + 44 * u, cw = main.xMax - 44 * u - cx;
        Color sub = Color.Lerp(rc, InkC, 0.45f); sub.a = enter;
        Ink(new Rect(cx, main.y + 46 * u, cw, 30 * u), "Rock in Brazil apresenta", TStyle(fontBodyBold, 22, TextAnchor.MiddleLeft, u), sub);
        float fieldsTop = main.yMax - 120 * u;
        var artistS = TStyle(fontBody, 28, TextAnchor.UpperLeft, u, false);
        float titleMax = fieldsTop - (main.y + 80 * u) - 52 * u;
        var titleS = FitStyle(fontDisplay, 88, 44, songName, cw, titleMax, TextAnchor.UpperLeft, u);
        float titleH = Mathf.Min(titleS.CalcHeight(new GUIContent(songName), cw), titleMax);
        Ink(new Rect(cx, main.y + 76 * u, cw, titleH), songName, titleS, ink);
        Ink(new Rect(cx, main.y + 80 * u + titleH, cw, 40 * u), songArtist, artistS, new Color(ink.r, ink.g, ink.b, 0.75f * enter));
        // campos do ingresso
        string[] lab = { "Palco", "Dificuldade", "Duração" };
        string[] val = { fichaRegion >= 0 ? RegionNames[fichaRegion] : "Internacional", DiffNames[(int)difficulty],
                         music != null && music.clip != null ? FormatTime(music.clip.length) : "—" };
        float fy = main.yMax - 104 * u, fw = cw / 3f;   // (fieldsTop = fy - 16)
        Box(new Rect(cx, fy - 16 * u, cw, 2 * u), new Color(ink.r, ink.g, ink.b, 0.15f * enter));
        for (int i = 0; i < 3; i++)
        {
            Ink(new Rect(cx + i * fw, fy, fw, 26 * u), lab[i], TStyle(fontBody, 19, TextAnchor.MiddleLeft, u), new Color(ink.r, ink.g, ink.b, 0.55f * enter));
            Ink(new Rect(cx + i * fw, fy + 26 * u, fw, 44 * u), val[i], TStyle(fontDisplay, 34, TextAnchor.MiddleLeft, u), ink);
        }

        // picote: os furos acendem com o carregamento
        float px = main.xMax;
        int holes = 15;
        for (int i = 0; i < holes; i++)
        {
            float hy = tk.y + 34 * u + i * (th - 68 * u) / (holes - 1);
            bool lit = i < Mathf.RoundToInt(prog * holes);
            float hr = 6 * u;
            Tex(new Rect(px - hr, hy - hr, hr * 2, hr * 2), discTex, lit ? new Color(rc.r, rc.g, rc.b, enter) : new Color(ink.r, ink.g, ink.b, 0.22f * enter));
        }

        // canhoto (é destacado no fim)
        Matrix4x4 beforeStub = GUI.matrix;
        if (tear > 0f)
        {
            GUIUtility.RotateAroundPivot(tear * 16f, new Vector2(px, tk.yMax));
            GUI.matrix = Matrix4x4.TRS(new Vector3(tear * 40f * u, tear * tear * 260f * u, 0f), Quaternion.identity, Vector3.one) * GUI.matrix;
        }
        float sa = enter * (1f - tear * tear);
        Rect stub = new Rect(px, tk.y, stubW, th);
        Paper(stub, new Color(PaperC.r * 0.96f, PaperC.g * 0.95f, PaperC.b * 0.93f, sa), u);
        Color sInk = InkC; sInk.a = sa;
        Ink(new Rect(stub.x + 30 * u, stub.y + 40 * u, stubW - 60 * u, 30 * u), "Ingresso", TStyle(fontBodyBold, 22, TextAnchor.MiddleLeft, u), new Color(sInk.r, sInk.g, sInk.b, 0.6f * sa));
        int serial = 100;
        foreach (char ch in songName ?? "") serial = (serial * 31 + ch) % 9000;
        serial += 100;
        Ink(new Rect(stub.x + 30 * u, stub.y + 70 * u, stubW - 60 * u, 64 * u), "Nº " + serial.ToString("0000"), TStyle(fontDisplay, 50, TextAnchor.MiddleLeft, u), sInk);
        // código de barras
        var rng = new System.Random(serial);
        float bx = stub.x + 30 * u, bxEnd = stub.xMax - 30 * u, by = stub.y + 160 * u, bh = 170 * u;
        while (bx < bxEnd)
        {
            float w = (1 + rng.Next(4)) * 2.2f * u;
            if (bx + w > bxEnd) break;
            if (rng.Next(3) > 0) Box(new Rect(bx, by, w, bh), sInk);
            bx += w + 2.2f * u;
        }
        Ink(new Rect(stub.x + 30 * u, by + bh + 12 * u, stubW - 60 * u, 26 * u), "Válido para um show", TStyle(fontBody, 18, TextAnchor.MiddleLeft, u), new Color(sInk.r, sInk.g, sInk.b, 0.55f * sa));
        GUI.matrix = beforeStub;
        // entalhes do picote (em cima e embaixo)
        float nr = 16 * u;
        Tex(new Rect(px - nr, tk.y - nr, nr * 2, nr * 2), discTex, new Color(NightC.r, NightC.g, NightC.b, enter));
        Tex(new Rect(px - nr, tk.yMax - nr, nr * 2, nr * 2), discTex, new Color(NightC.r, NightC.g, NightC.b, enter));
        GUI.matrix = old;

        // ---------- legenda: carregando + curiosidade ----------
        float ly = tk.yMax + 96 * u;
        string msg = tear > 0f ? "Ingresso validado. Bom show!" : LoadingMsgs[(int)(t / 0.8f) % LoadingMsgs.Length];
        Shadowed(new Rect(0, ly, Screen.width, 36 * u), msg, TStyle(fontBodyBold, 28, TextAnchor.MiddleCenter, u), new Color(PaperC.r, PaperC.g, PaperC.b, 0.9f * enter));
        int ri = fichaRegion >= 0 && fichaRegion < 5 ? fichaRegion : 5;
        string tip = RegionTips[ri][(selectedSong < 0 ? 0 : selectedSong) % RegionTips[ri].Length];
        float tipW = Mathf.Min(1100 * u, Screen.width - 120 * u);
        Shadowed(new Rect((Screen.width - tipW) / 2f, Screen.height - 150 * u, tipW, 80 * u), "Você sabia? " + tip,
                 TStyle(fontBody, 24, TextAnchor.MiddleCenter, u), new Color(PaperC.r, PaperC.g, PaperC.b, 0.62f * Mathf.Clamp01((t - 0.3f) * 3f)));
    }

    void UpdateCrowd()
    {
        if (crowdPeople.Count == 0) return;

        // detecta cada batida (o pulso sobe de repente) e mede o tempo entre elas
        if (beatPulse > prevCrowdPulse + 0.3f)
        {
            float now = Time.time;
            if (lastCrowdBeat > 0f)
            {
                float iv = now - lastCrowdBeat;
                if (iv > 0.25f && iv < 1.6f) crowdBeatLen = Mathf.Lerp(crowdBeatLen, iv, 0.5f);
            }
            lastCrowdBeat = now;
            crowdBeatCount++;
        }
        prevCrowdPulse = beatPulse;
        float beatPh = BeatPhase;

        // quanto a plateia está animada: sequência, Poder Estelar e medidor de rock
        bool playing = !inMenu && !showingFicha && !finished;
        int stars = finished ? ResultStars() : 0;
        float target = inMenu || showingFicha ? 0.45f : Mathf.Clamp01(0.2f + streak / 60f);
        if (starActive && playing) target = 1f;
        if (playing && rock < 0.33f) target *= 0.25f;
        if (finished) target = failed ? 0.05f : stars >= 3 ? 1f : 0.55f;
        bool lightersOn = (playing && streak >= 50) || (finished && !failed && stars >= 4);
        crowdExcite = Mathf.MoveTowards(crowdExcite, target, Time.deltaTime * 0.6f);
        bool frozen = (playing && rock < 0.33f) || (finished && failed);   // plateia desanimada: quase não se mexe

        // cor da luz do palco sobre a plateia
        Color[] pal = themeIdx >= 0 ? Themes[themeIdx].lights : laneColors;
        Color lc = starActive ? SPColor : pal[measureCount % pal.Length];
        float bright = 0.55f + 0.15f * beatPulse + 0.2f * crowdExcite;
        if (frozen) lc = new Color(1f, 0.35f, 0.3f);
        Color tint = Color.Lerp(Color.white, lc, 0.3f) * bright;
        tint.a = 1f;
        crowdMat.color = tint;
        UpdateBand(tint);

        // refrão: a plateia inteira canta junto com as mãos pra cima, balançando sincronizada
        string sec = (sectionName ?? "").ToLowerInvariant();
        bool chorus = playing && !frozen && crowdExcite > 0.25f && (sec.Contains("chorus") || sec.Contains("refr") || sec.Contains("coro"));
        singAlong = Mathf.MoveTowards(singAlong, chorus ? 1f : 0f, Time.deltaTime * 2f);
        bool moshOn = playing && !frozen && streak >= 100;
        if (moshOn && moshAmount <= 0f) LedMessage("RODA PUNK!", new Color(1f, 0.4f, 0.2f));
        moshAmount = Mathf.MoveTowards(moshAmount, moshOn ? 1f : 0f, Time.deltaTime * 0.8f);

        float time = Time.time, tau = Mathf.PI * 2f;
        foreach (CrowdPerson p in crowdPeople)
        {
            bool hype = crowdExcite > p.threshold * 0.95f + 0.05f;
            bool sing = singAlong > p.threshold * 0.9f + 0.05f && !p.mosh;   // entra no refrão aos poucos
            int anim = sing ? 9 : hype ? p.hypeAnim : p.calmAnim;
            if (p.mosh && moshAmount > 0.5f) anim = 6;
            bool twoBeats = AnimTwoBeats(anim);
            float ph = twoBeats ? ((crowdBeatCount & 1) + beatPh) * 0.5f : beatPh;
            if (!sing) ph = (ph + p.offset) % 1f;          // no refrão todo mundo junto, sem atraso
            if (frozen) ph = 0.5f;
            int f = Mathf.Clamp((int)(ph * CrowdFrames), 0, CrowdFrames - 1);
            int slot = sing ? 2 : (hype || (p.mosh && moshAmount > 0.5f)) ? 1 : 0;
            Mesh m = crowdMeshes[p.style, slot, f, p.lod];
            if (m != p.current) { p.current = m; p.mf.sharedMesh = m; }
            p.up = hype;

            // pulo de verdade (sobe e desce) pra quem está pulando
            float jump = AnimJumps(anim) && !frozen ? Mathf.Max(0f, Mathf.Sin(tau * ph)) * (anim == 6 ? 0.16f + 0.18f * crowdExcite : 0.1f + 0.2f * crowdExcite) * p.energy : 0f;
            float sway = Mathf.Sin(time * (1.1f + p.energy * 0.4f) + p.swayPhase) * 0.025f;
            p.tr.position = p.basePos + new Vector3(sway, jump, 0f);
            UpdateSignsAndMosh(p, playing, Time.deltaTime);

            if (p.lighter != null)
            {
                bool lit = lightersOn && hype && !sing && !p.mosh;
                if (lit != p.lit) { p.lit = lit; p.lighter.gameObject.SetActive(lit); }
                if (lit)
                {
                    float fl = 0.24f + 0.06f * Mathf.Sin(time * 17f + p.swayPhase * 5f);   // chama tremendo
                    p.lighter.localScale = new Vector3(fl, fl, 1f);
                }
            }
        }
    }

    // =================================================================
    //  câmera viva: treme nos acordes e se aproxima no Poder Estelar
    // =================================================================
    void UpdateCamera()
    {
        if (!autoSetupCamera || cam == null) return;
        camShake = Mathf.Max(0f, camShake - Time.deltaTime * 3f);
        camZoom = Mathf.MoveTowards(camZoom, starActive && !finished ? 1f : 0f, Time.deltaTime * 1.5f);
        float z = Mathf.SmoothStep(0f, 1f, camZoom);
        Vector3 basePos = new Vector3(0f, 3.8f - 0.25f * z, -4.5f + 0.6f * z);

        // câmera de abertura: durante a contagem ela vem voando por cima da plateia e desce até a pista
        float ct = (float)clock;
        if (openingCamera && !finished && startDelay > 1f && ct < -0.7f && ct >= -startDelay - 0.1f)
        {
            float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-startDelay, -0.7f, ct));
            Vector3 p0 = new Vector3(-10f, 13f, 30f), p1 = new Vector3(6f, 9f, 8f), p2 = basePos;
            Vector3 pos = p0 * ((1f - k) * (1f - k)) + p1 * (2f * k * (1f - k)) + p2 * (k * k);
            Vector3 look = new Vector3(0f, 0f, 16f) * (1f - k) + new Vector3(0f, 0f, 7f) * k;
            cam.position = pos;
            cam.LookAt(look);
            return;
        }
        float n = Time.time * 28f;
        Vector3 shake = new Vector3(Mathf.PerlinNoise(n, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, n) - 0.5f, 0f) * (camShake * camShake * 0.16f);
        cam.position = basePos + shake;
        cam.LookAt(new Vector3(0f, 0f, 7f) + shake * 0.4f);
    }

    // =================================================================
    //  fogos de artifício atrás da plateia
    // =================================================================
    class Rocket { public Transform tr; public Vector3 vel; public float fuse; public Color col; }
    readonly List<Rocket> rockets = new List<Rocket>();
    ParticleSystem fireworkPS;
    Material rocketMat;
    AudioClip boomClip;
    int pendingRockets;
    float nextRocketTime;

    void LaunchFireworks(int n) { pendingRockets += n; }

    ParticleSystem MakeFireworks(Transform parent)
    {
        GameObject go = new GameObject("Fogos");
        go.transform.SetParent(parent, false);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.maxParticles = 4000;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.9f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 8f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
        main.gravityModifier = 0.35f;
        var emission = ps.emission;
        emission.rateOverTime = 0f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.2f;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = grad;
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));
        var rend = go.GetComponent<ParticleSystemRenderer>();
        rend.sharedMaterial = Mat(sparkTex, Color.white, QLights);
        rend.renderMode = ParticleSystemRenderMode.Billboard;
        rend.shadowCastingMode = ShadowCastingMode.Off;
        rocketMat = Mat(glowTex, Color.white, QLights);
        boomClip = MakeBoomClip();
        return ps;
    }

    void UpdateFireworks()
    {
        if (fireworkPS == null) return;
        if (pendingRockets > 0 && Time.time >= nextRocketTime)
        {
            pendingRockets--;
            nextRocketTime = Time.time + Random.Range(0.15f, 0.35f);
            Color[] cols = { new Color(1f, 0.3f, 0.3f), new Color(1f, 0.85f, 0.2f), new Color(0.3f, 1f, 0.4f), new Color(0.3f, 0.6f, 1f), new Color(0.9f, 0.4f, 1f), new Color(1f, 0.6f, 0.2f) };
            GameObject q = MakeQuad("Rojao", rocketMat, null);
            q.transform.position = new Vector3(Random.Range(-22f, 22f), -1f, Random.Range(38f, 42f));
            q.transform.localScale = new Vector3(0.7f, 0.7f, 1f);
            rockets.Add(new Rocket { tr = q.transform, vel = new Vector3(Random.Range(-1.5f, 1.5f), Random.Range(14f, 18f), 0f), fuse = Random.Range(0.85f, 1.15f), col = cols[Random.Range(0, cols.Length)] });
        }
        for (int i = rockets.Count - 1; i >= 0; i--)
        {
            Rocket r = rockets[i];
            r.fuse -= Time.deltaTime;
            r.vel.y -= 9f * Time.deltaTime;
            r.tr.position += r.vel * Time.deltaTime;
            // rastro do rojão subindo
            fireworkPS.Emit(new ParticleSystem.EmitParams { position = r.tr.position, velocity = new Vector3(0f, -1f, 0f), startSize = 0.18f, startLifetime = 0.35f, startColor = new Color(1f, 0.85f, 0.6f) }, 1);
            if (r.fuse > 0f) continue;
            // estouro
            fireworkPS.transform.position = r.tr.position;
            fireworkPS.Emit(new ParticleSystem.EmitParams { startColor = r.col }, 140);
            fireworkPS.Emit(new ParticleSystem.EmitParams { startColor = Color.Lerp(r.col, Color.white, 0.7f) }, 40);
            if (sfx != null && boomClip != null) sfx.PlayOneShot(boomClip, 0.35f);
            Destroy(r.tr.gameObject);
            rockets.RemoveAt(i);
        }
    }

    // estouro abafado de fogos (ruído com o grave caindo)
    AudioClip MakeBoomClip()
    {
        int rate = 44100, n = (int)(rate * 0.9f);
        var data = new float[n];
        var rng = new System.Random(5);
        float lp = 0f, ph = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            float noise = (float)rng.NextDouble() * 2f - 1f;
            lp += (noise - lp) * 0.08f;
            ph += (60f + 60f * Mathf.Exp(-t * 10f)) / rate;
            float env = Mathf.Exp(-t * 4.5f) * Mathf.Clamp01(t * 300f);
            data[i] = Mathf.Clamp((lp * 1.8f + Mathf.Sin(ph * 6.2832f) * 0.6f) * env, -1f, 1f);
        }
        AudioClip clip = AudioClip.Create("Fogos", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // =================================================================
    //  telão de LED atrás da plateia
    // =================================================================
    Transform ledRoot;
    Renderer ledArtR, ledGlowR;
    TextMesh ledTitle, ledArtist, ledRegion, ledMsg;
    float ledMsgTimer, ledBoot = -1f;
    Color ledMsgColor = Color.white;
    static readonly Vector3 LedCenter = new Vector3(0f, 6.1f, 38f);
    const float LedW = 20f, LedH = 6.6f;

    TextMesh MakeLedText(string nm, Transform parent, Vector3 localPos, TextAnchor anchor)
    {
        var go = new GameObject(nm);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        var tm = go.AddComponent<TextMesh>();
        Font f = uiFont != null ? uiFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        tm.font = f;
        tm.fontSize = 80;
        tm.anchor = anchor;
        tm.alignment = TextAlignment.Left;
        var mr = go.GetComponent<MeshRenderer>();
        if (f != null) mr.sharedMaterial = f.material;   // material da própria fonte (se atualiza junto com ela)
        return tm;
    }

    // ajusta o tamanho do texto pra caber na largura do telão
    static void FitLedText(TextMesh tm, string text, float height, float maxWidth)
    {
        tm.text = text;
        float perChar = height * 0.68f;
        float h = text.Length * perChar > maxWidth ? maxWidth / (text.Length * 0.68f) : height;
        tm.characterSize = h * 10f / tm.fontSize;
    }

    // malha de "pontinhos" do LED: quad com UV repetido muitas vezes
    Texture2D LedDotTex()
    {
        const int S = 16;
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat };
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float dx = (x + 0.5f) / S - 0.5f, dy = (y + 0.5f) / S - 0.5f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                tex.SetPixel(x, y, new Color(0f, 0f, 0f, Mathf.Clamp01((d - 0.3f) * 8f) * 0.85f));
            }
        tex.Apply();
        return tex;
    }

    void BuildLED(Transform stage)
    {
        ledRoot = new GameObject("TelaoLED").transform;
        ledRoot.SetParent(stage, false);
        ledRoot.position = LedCenter;

        // brilho atrás, moldura e fundo
        GameObject glow = MakeQuad("BrilhoTelao", Mat(glowTex, new Color(0.4f, 0.5f, 1f, 0.35f), QLights), ledRoot);
        glow.transform.localPosition = new Vector3(0f, 0f, 0.6f);
        glow.transform.localScale = new Vector3(LedW * 1.6f, LedH * 2.2f, 1f);
        ledGlowR = glow.GetComponent<Renderer>();
        GameObject frame = MakeQuad("Moldura", Mat(Texture2D.whiteTexture, new Color(0.05f, 0.05f, 0.07f, 1f), QLights), ledRoot);
        frame.transform.localPosition = new Vector3(0f, 0f, 0.4f);
        frame.transform.localScale = new Vector3(LedW + 0.8f, LedH + 0.8f, 1f);
        GameObject bg = MakeQuad("FundoTelao", Mat(Texture2D.whiteTexture, new Color(0.03f, 0.03f, 0.08f, 1f), QLights), ledRoot);
        bg.transform.localPosition = new Vector3(0f, 0f, 0.3f);
        bg.transform.localScale = new Vector3(LedW, LedH, 1f);
        // estrutura (duas torres segurando o telão)
        for (int sd = -1; sd <= 1; sd += 2)
        {
            GameObject tw = MakeQuad("Torre", Mat(Texture2D.whiteTexture, new Color(0.08f, 0.08f, 0.1f, 1f), QLights), ledRoot);
            tw.transform.localPosition = new Vector3(sd * (LedW / 2f + 0.9f), -4f, 0.45f);
            tw.transform.localScale = new Vector3(0.6f, LedH + 9f, 1f);
        }

        // capa do álbum
        GameObject art = MakeQuad("CapaTelao", Mat(Texture2D.whiteTexture, Color.white, QCrowd), ledRoot);   // fila acima do fundo do telão (senão some atrás dele)
        float artS = LedH - 1f;
        art.transform.localPosition = new Vector3(-LedW / 2f + 0.5f + artS / 2f, 0f, 0.2f);
        art.transform.localScale = new Vector3(artS, artS, 1f);
        ledArtR = art.GetComponent<Renderer>();

        // textos
        float tx = -LedW / 2f + artS + 1.3f;
        ledTitle = MakeLedText("TituloTelao", ledRoot, new Vector3(tx, 1.6f, 0.1f), TextAnchor.MiddleLeft);
        ledArtist = MakeLedText("ArtistaTelao", ledRoot, new Vector3(tx, 0.1f, 0.1f), TextAnchor.MiddleLeft);
        ledRegion = MakeLedText("RegiaoTelao", ledRoot, new Vector3(tx, -1.7f, 0.1f), TextAnchor.MiddleLeft);
        ledMsg = MakeLedText("MensagemTelao", ledRoot, new Vector3(0f, 0f, 0.1f), TextAnchor.MiddleCenter);
        ledMsg.alignment = TextAlignment.Center;
        ledMsg.gameObject.SetActive(false);

        // pontinhos do LED por cima de tudo
        GameObject dots = MakeQuad("PontosLED", Mat(LedDotTex(), Color.white, QHighway), ledRoot);   // desenhado por cima do texto
        dots.transform.localPosition = new Vector3(0f, 0f, 0.0f);
        dots.transform.localScale = new Vector3(LedW, LedH, 1f);
        Mesh dm = dots.GetComponent<MeshFilter>().mesh;
        Vector2[] uv = dm.uv;
        for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(uv[i].x * 150f, uv[i].y * 50f);
        dm.uv = uv;

        ledRoot.gameObject.SetActive(false);
    }

    // preenche o telão com a música escolhida (chamado no começo da música)
    void SetupLED()
    {
        if (ledRoot == null || inMenu) return;
        ledRoot.gameObject.SetActive(true);
        if (albumArt != null) ledArtR.material.mainTexture = albumArt;
        Color rc = fichaRegion >= 0 ? RegionColors[fichaRegion] : new Color(1f, 0.84f, 0f);
        float textW = LedW - (LedH - 1f) - 2.2f;
        FitLedText(ledTitle, songName.ToUpper(), 1.5f, textW);
        ledTitle.color = Color.white;
        FitLedText(ledArtist, songArtist, 0.95f, textW);
        ledArtist.color = new Color(1f, 0.85f, 0.4f);
        FitLedText(ledRegion, fichaRegion >= 0 ? "REGIÃO " + RegionNames[fichaRegion].ToUpper() : "PALCO INTERNACIONAL", 0.85f, textW);
        ledRegion.color = rc;
        Color g = rc; g.a = 0.35f;
        ledGlowR.material.color = g;
        ledBoot = 0f;
        SetupSigns();
    }

    // mensagem grande no telão (sequência, Poder Estelar...)
    void LedMessage(string text, Color c)
    {
        if (ledMsg == null || ledRoot == null || !ledRoot.gameObject.activeSelf) return;
        FitLedText(ledMsg, text, 2.2f, LedW - 1.5f);
        ledMsgColor = c;
        ledMsgTimer = 2.2f;
    }

    void UpdateLED()
    {
        if (ledRoot == null || !ledRoot.gameObject.activeSelf) return;
        // "liga" o telão de cima pra baixo no começo
        if (ledBoot >= 0f && ledBoot < 1f)
        {
            ledBoot += Time.deltaTime * 1.2f;
            ledRoot.localScale = new Vector3(1f, Mathf.SmoothStep(0.02f, 1f, Mathf.Clamp01(ledBoot)), 1f);
        }
        bool msg = ledMsgTimer > 0f;
        if (msg) ledMsgTimer -= Time.deltaTime;
        if (ledMsg.gameObject.activeSelf != msg)
        {
            ledMsg.gameObject.SetActive(msg);
            ledTitle.gameObject.SetActive(!msg);
            ledArtist.gameObject.SetActive(!msg);
            ledRegion.gameObject.SetActive(!msg);
            ledArtR.gameObject.SetActive(!msg);
        }
        if (msg)
        {
            // pisca no ritmo
            Color c = Color.Lerp(ledMsgColor, Color.white, beatPulse * 0.5f);
            c.a = 0.75f + 0.25f * Mathf.Sin(Time.time * 18f);
            ledMsg.color = c;
        }
        // leve variação de brilho na batida, como um telão de verdade
        float fl = 0.9f + 0.1f * beatPulse;
        ledArtR.material.color = new Color(fl, fl, fl, 1f);
    }

    // =================================================================
    //  pirotecnia: colunas de fogo
    // =================================================================
    ParticleSystem[] pyro;
    Renderer[] pyroGlow;
    float pyroTimer;
    AudioClip pyroClip;
    static readonly Vector3[] PyroSpots = { new Vector3(-3.95f, 0f, 21f), new Vector3(3.95f, 0f, 21f), new Vector3(-6.4f, 0.6f, 6.3f), new Vector3(7.0f, 0.8f, 8.4f) };

    void BuildPyro(Transform stage)
    {
        pyro = new ParticleSystem[PyroSpots.Length];
        pyroGlow = new Renderer[PyroSpots.Length];
        Material fireMat = Mat(glowTex, Color.white, QCrowd + 1);
        for (int i = 0; i < PyroSpots.Length; i++)
        {
            GameObject go = new GameObject("ColunaDeFogo");
            go.transform.SetParent(stage, false);
            go.transform.position = PyroSpots[i];
            go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.maxParticles = 800;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.75f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(8f, 12f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.7f, 1.3f);
            main.gravityModifier = -0.2f;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 6f;
            shape.radius = 0.15f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.95f, 0.6f), 0f), new GradientColorKey(new Color(1f, 0.55f, 0.1f), 0.35f), new GradientColorKey(new Color(0.8f, 0.15f, 0.05f), 0.75f), new GradientColorKey(new Color(0.2f, 0.05f, 0.05f), 1f) },
                         new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 1.6f));
            var rend = go.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = fireMat;
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            ps.Play();
            pyro[i] = ps;

            // clarão laranja na base enquanto o fogo sobe
            GameObject g = MakeQuad("ClaraoFogo", Mat(glowTex, new Color(1f, 0.5f, 0.1f, 0f), QCrowd + 1), stage);
            g.transform.position = PyroSpots[i] + new Vector3(0f, 1.5f, 0.2f);
            g.transform.localScale = new Vector3(5f, 6f, 1f);
            pyroGlow[i] = g.GetComponent<Renderer>();
        }
        pyroClip = MakePyroClip();
    }

    void FirePyro()
    {
        if (pyro == null) return;
        pyroTimer = 1.3f;
        if (sfx != null && pyroClip != null) sfx.PlayOneShot(pyroClip, 0.5f);
        camShake = Mathf.Max(camShake, 0.5f);
    }

    void UpdatePyro()
    {
        if (pyro == null) return;
        bool on = pyroTimer > 0f;
        if (on) pyroTimer -= Time.deltaTime;
        float rate = on ? 160f : 0f;
        float k = Mathf.Clamp01(pyroTimer / 1.3f);
        for (int i = 0; i < pyro.Length; i++)
        {
            var em = pyro[i].emission;
            em.rateOverTime = rate;
            Color c = new Color(1f, 0.5f, 0.1f, on ? 0.55f * Mathf.Sqrt(k) + 0.15f * Random.value : 0f);
            pyroGlow[i].material.color = c;
        }
    }

    // "fuuum" das colunas de fogo
    AudioClip MakePyroClip()
    {
        int rate = 44100, n = (int)(rate * 1.4f);
        var data = new float[n];
        var rng = new System.Random(9);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            float noise = (float)rng.NextDouble() * 2f - 1f;
            lp += (noise - lp) * (0.05f + 0.1f * Mathf.Exp(-t * 3f));
            float env = Mathf.Clamp01(t * 25f) * Mathf.Exp(-t * 2.2f);
            data[i] = Mathf.Clamp(lp * env * 3.2f, -1f, 1f);
        }
        AudioClip clip = AudioClip.Create("Fogo", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // =================================================================
    //  flashes de câmera de celular no meio do público
    // =================================================================
    readonly List<Transform> phoneFlashes = new List<Transform>();
    readonly List<float> phoneFlashLife = new List<float>();
    Material flashMat;

    void UpdatePhoneFlashes()
    {
        if (crowdPeople.Count == 0) return;
        if (flashMat == null)
        {
            flashMat = Mat(glowTex, new Color(1f, 1f, 1f, 0.95f), QCrowd + 1);
            for (int i = 0; i < 24; i++)
            {
                GameObject q = MakeQuad("FlashCelular", flashMat, null);
                q.SetActive(false);
                phoneFlashes.Add(q.transform);
                phoneFlashLife.Add(0f);
            }
        }
        // mais flashes quando a plateia está animada
        float chance = (2f + 10f * crowdExcite) * Time.deltaTime;
        for (int i = 0; i < phoneFlashes.Count; i++)
        {
            Transform f = phoneFlashes[i];
            if (phoneFlashLife[i] > 0f)
            {
                phoneFlashLife[i] -= Time.deltaTime;
                float a = Mathf.Clamp01(phoneFlashLife[i] / 0.12f);
                f.localScale = new Vector3(0.55f * a + 0.1f, 0.55f * a + 0.1f, 1f);
                if (phoneFlashLife[i] <= 0f) f.gameObject.SetActive(false);
            }
            else if (Random.value < chance / phoneFlashes.Count * 4f)
            {
                CrowdPerson p = crowdPeople[Random.Range(0, crowdPeople.Count)];
                f.position = p.tr.position + p.tr.rotation * new Vector3(0.3f, 1.9f, -0.2f);
                f.gameObject.SetActive(true);
                phoneFlashLife[i] = 0.12f;
            }
        }
    }

    // efeitos de show que rodam em todo frame (fora dos menus)
    void UpdateShowFx()
    {
        UpdateLED();
        UpdatePyro();
        UpdatePhoneFlashes();
    }

    // =================================================================
    //  transição entre telas: faixas nas cores do Brasil varrendo a tela
    // =================================================================
    static bool wipeInPending;        // a cena anterior começou a transição e a nova termina
    int wipeMode;                     // 0 nada, 1 cobrindo, 2 revelando
    float wipeStart;
    System.Action wipeAction;
    const float WipeDur = 0.38f;

    void Transition(System.Action action)
    {
        if (wipeMode == 1) return;
        wipeMode = 1;
        wipeStart = Time.unscaledTime;
        wipeAction = action;
    }

    // devolve true enquanto a tela está sendo coberta (o jogo espera)
    bool UpdateWipe()
    {
        if (wipeMode == 1)
        {
            if (Time.unscaledTime - wipeStart >= WipeDur)
            {
                System.Action a = wipeAction;
                wipeAction = null;
                wipeMode = 2;
                wipeStart = Time.unscaledTime;
                if (a != null) a();
            }
            return true;
        }
        if (wipeMode == 2 && Time.unscaledTime - wipeStart >= WipeDur) wipeMode = 0;
        return false;
    }

    void DrawWipe()
    {
        if (wipeMode == 0) return;
        float u = Screen.height / 1080f;
        float p = Mathf.Clamp01((Time.unscaledTime - wipeStart) / WipeDur);
        float e = p * p * (3f - 2f * p);
        float W = Screen.width, H = Screen.height, big = W * 2.2f;
        Color green = new Color(0f, 0.61f, 0.23f), yellow = new Color(1f, 0.87f, 0f), blue = new Color(0f, 0.18f, 0.5f), white = Color.white;

        Matrix4x4 old = GUI.matrix;
        GUIUtility.RotateAroundPivot(-12f, new Vector2(W / 2f, H / 2f));
        float x = Mathf.Lerp(-0.45f * W, 1.45f * W, e);
        if (wipeMode == 1)
        {
            // cobrindo: a borda da frente anda da esquerda pra direita
            Box(new Rect(x - big, -H, big - 160 * u, 3 * H), green);
            Box(new Rect(x - 160 * u, -H, 80 * u, 3 * H), yellow);
            Box(new Rect(x - 80 * u, -H, 60 * u, 3 * H), blue);
            Box(new Rect(x - 20 * u, -H, 20 * u, 3 * H), white);
        }
        else
        {
            // revelando: a borda de trás sai pela direita
            Box(new Rect(x, -H, 20 * u, 3 * H), white);
            Box(new Rect(x + 20 * u, -H, 60 * u, 3 * H), blue);
            Box(new Rect(x + 80 * u, -H, 80 * u, 3 * H), yellow);
            Box(new Rect(x + 160 * u, -H, big, 3 * H), green);
        }
        GUI.matrix = old;

        // logo no meio enquanto a tela está coberta
        float la = wipeMode == 1 ? Mathf.SmoothStep(0f, 1f, (p - 0.55f) / 0.45f) : 1f - Mathf.SmoothStep(0f, 1f, p / 0.45f);
        if (la > 0f && logoTex != null)
        {
            float lw = 520 * u, lh = lw * 760f / 1600f;
            Tex(new Rect((W - lw) / 2f, (H - lh) / 2f, lw, lh), logoTex, new Color(1, 1, 1, la));
        }
    }

    void BuildBoard()
    {
        Transform root = new GameObject("Pista").transform;
        boardRoot = root;
        float width = HighwayWidth;
        float midZ = (trackLength + 1f) / 2f - 1f;

        // braço da guitarra (textura rola com a música)
        GameObject hw = MakeQuad("Braco", Mat(HighwayTex(), Color.white, QHighway), root);
        highwayR = hw.GetComponent<Renderer>();
        hw.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        hw.transform.localScale = new Vector3(width, trackLength + 1f, 1f);
        hw.transform.position = new Vector3(0f, 0f, midZ);
        highwayMesh = hw.GetComponent<MeshFilter>().mesh;
        highwayVerts = highwayMesh.vertices;
        highwayUV = new Vector2[highwayVerts.Length];

        // camada azul do Poder Estelar
        GameObject ov = MakeQuad("PoderEstelar", Mat(Texture2D.whiteTexture, Color.clear, QOverlay), root);
        ov.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        ov.transform.localScale = new Vector3(width, trackLength + 1f, 1f);
        ov.transform.position = new Vector3(0f, 0.002f, midZ);
        spOverlay = ov.GetComponent<Renderer>();

        // trilhos neon nas laterais
        rails = new Renderer[2];
        for (int s = 0; s < 2; s++)
        {
            GameObject rl = MakeQuad("Trilho", Mat(Texture2D.whiteTexture, Color.white, QRails), root);
            rl.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            rl.transform.localScale = new Vector3(0.09f, trackLength + 1f, 1f);
            rl.transform.position = new Vector3((s == 0 ? -1f : 1f) * (width / 2f - 0.05f), 0.01f, midZ);
            rails[s] = rl.GetComponent<Renderer>();
        }

        // fade no horizonte
        GameObject fade = MakeQuad("Fade", Mat(FadeTex(), Color.white, QFade), root);
        fade.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        float fadeLen = trackLength * 0.45f;
        fade.transform.localScale = new Vector3(width + 0.3f, fadeLen, 1f);
        fade.transform.position = new Vector3(0f, 0.03f, trackLength - fadeLen / 2f + 0.01f);

        // botões, chamas e faíscas
        strikers = new MeshFilter[laneCount];
        glows = new Transform[laneCount];
        glowRenderers = new Renderer[laneCount];
        sparks = new ParticleSystem[laneCount];
        glowTimer = new float[laneCount];
        holdingNote = new ActiveNote[laneCount];
        Material sparkMat = Mat(sparkTex, Color.white, QSparks);

        for (int i = 0; i < laneCount; i++)
        {
            GameObject s = new GameObject("Botao" + i);
            s.transform.SetParent(root, false);
            s.transform.position = new Vector3(LaneX(i), 0f, 0f);
            strikers[i] = s.AddComponent<MeshFilter>();
            strikers[i].sharedMesh = strikerMeshes[i];
            var sr = s.AddComponent<MeshRenderer>();
            sr.sharedMaterial = strikerMat;
            sr.shadowCastingMode = ShadowCastingMode.Off;

            GameObject g = MakeQuad("Chama" + i, glowMats[i], root);
            g.transform.position = new Vector3(LaneX(i), 0.35f, 0f);
            g.SetActive(false);
            glows[i] = g.transform;
            glowRenderers[i] = g.GetComponent<Renderer>();

            if (hitSparks) sparks[i] = MakeSparks(root, new Vector3(LaneX(i), 0.1f, 0f), sparkMat);
        }

        // Poder Estelar: faíscas azuis subindo pelos dois lados da pista
        starRain = new ParticleSystem[2];
        for (int sd = 0; sd < 2; sd++)
        {
            float x = (sd == 0 ? -1f : 1f) * (width / 2f + 0.35f);
            ParticleSystem ps = MakeSparks(root, new Vector3(x, 0f, 9f), Mat(sparkTex, Color.white, QSparks));
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.22f);
            main.gravityModifier = -0.15f;
            main.startColor = new ParticleSystem.MinMaxGradient(SPColor, Color.Lerp(SPColor, Color.white, 0.6f));
            main.maxParticles = 600;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(0.4f, 20f, 0.1f);
            var em = ps.emission;
            em.rateOverTime = 0f;
            ps.Play();
            starRain[sd] = ps;
        }

        // multiplicador 4x: chamas subindo pelas bordas da pista
        railFire = new ParticleSystem[2];
        Material fireMat2 = Mat(glowTex, Color.white, QSparks);
        for (int sd = 0; sd < 2; sd++)
        {
            float x = (sd == 0 ? -1f : 1f) * (width / 2f + 0.12f);
            ParticleSystem ps = MakeSparks(root, new Vector3(x, 0f, 9f), fireMat2);
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
            main.gravityModifier = -0.25f;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.3f), new Color(1f, 0.35f, 0.05f));
            main.maxParticles = 700;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(0.12f, 20f, 0.05f);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.95f, 0.6f), 0f), new GradientColorKey(new Color(1f, 0.45f, 0.08f), 0.4f), new GradientColorKey(new Color(0.6f, 0.08f, 0.04f), 1f) },
                         new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            var em = ps.emission;
            em.rateOverTime = 0f;
            ps.Play();
            railFire[sd] = ps;
        }

        // anéis de luz do acerto "PERFEITO"
        perfectRingTex = CircleTex(128, (r, y) => new Color(1, 1, 1, Mathf.Clamp01(1f - Mathf.Abs(r - 0.86f) * 12f)));
        for (int i = 0; i < 10; i++)
        {
            GameObject q = MakeQuad("AnelPerfeito", Mat(perfectRingTex, Color.white, QGlow), root);
            q.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            q.SetActive(false);
            perfectRings.Add(q.transform);
            perfectRingLife.Add(0f);
        }

        // linhas de tempo/compasso (pool)
        for (int i = 0; i < 48; i++)
        {
            GameObject b = MakeQuad("Batida", beatMat, root);
            b.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            b.SetActive(false);
            beatPool.Add(b.transform);
        }
    }

    ParticleSystem MakeSparks(Transform parent, Vector3 pos, Material mat)
    {
        GameObject go = new GameObject("Faiscas");
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f); // cone apontando pra cima

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 6.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.18f);
        main.gravityModifier = 1.3f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 300;

        var emission = ps.emission;
        emission.rateOverTime = 0f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 35f;
        shape.radius = 0.2f;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        col.color = grad;

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));

        var rend = go.GetComponent<ParticleSystemRenderer>();
        rend.sharedMaterial = mat;
        rend.renderMode = ParticleSystemRenderMode.Billboard;
        rend.shadowCastingMode = ShadowCastingMode.Off;
        return ps;
    }

    void EmitSparks(int lane, int count)
    {
        if (sparks == null || sparks[lane] == null) return;
        Color c = starActive ? SPColor : Color.Lerp(laneColors[lane], Color.white, 0.35f);
        var ep = new ParticleSystem.EmitParams { startColor = c };
        sparks[lane].Emit(ep, count);
    }

    void ScrollHighway(float t)
    {
        float tiles = (trackLength + 1f) / HighwayTile;
        float offset = t * noteSpeed / HighwayTile;
        for (int i = 0; i < highwayVerts.Length; i++)
            highwayUV[i] = new Vector2(highwayVerts[i].x + 0.5f, (highwayVerts[i].y + 0.5f) * tiles + offset);
        highwayMesh.uv = highwayUV;
    }

    void UpdateBeatLines(float t)
    {
        while (beatIndex < beatTimes.Count && beatTimes[beatIndex] < t - 0.3f) beatIndex++;

        int used = 0;
        for (int i = beatIndex; i < beatTimes.Count && used < beatPool.Count; i++)
        {
            float z = (beatTimes[i] - t) * noteSpeed;
            if (z > trackLength) break;
            Transform b = beatPool[used++];
            b.gameObject.SetActive(true);
            bool measure = beatIsMeasure[i];
            b.GetComponent<Renderer>().sharedMaterial = measure ? measureMat : beatMat;
            b.localScale = new Vector3(HighwayWidth - 0.4f, measure ? 0.07f : 0.035f, 1f);
            b.position = new Vector3(0f, 0.005f, z);
        }
        for (int i = used; i < beatPool.Count; i++) beatPool[i].gameObject.SetActive(false);
    }

    void UpdateStrikersAndGlow()
    {
        for (int i = 0; i < laneCount; i++)
        {
            bool held = KeyHeld(i);
            strikers[i].sharedMesh = held ? strikerPressedMeshes[i] : strikerMeshes[i];
            strikers[i].transform.localScale = Vector3.one * (held ? 0.92f : 1f + beatPulse * 0.04f);

            if (glowTimer[i] > 0) glowTimer[i] -= Time.deltaTime;
            bool on = glowTimer[i] > 0;
            glows[i].gameObject.SetActive(on);
            if (on)
            {
                glowRenderers[i].sharedMaterial = starActive ? glowSPMat : glowMats[i];
                float k = glowTimer[i] / 0.25f;                       // 1 -> 0
                float flicker = holdingNote[i] != null ? Random.Range(0.85f, 1.15f) : 1f;
                glows[i].localScale = Vector3.one * (1.0f + (1f - k) * 1.2f) * flicker;
                if (cam != null) glows[i].rotation = cam.rotation;    // sempre de frente pra câmera
            }
        }
    }

    void SetupCamera()
    {
        Camera c = Camera.main;
        if (c == null) return;
        c.orthographic = false;
        c.fieldOfView = 55f;
        c.farClipPlane = 200f;
        c.transform.position = new Vector3(0f, 3.8f, -4.5f);
        c.transform.LookAt(new Vector3(0f, 0f, 7f));
        c.clearFlags = CameraClearFlags.SolidColor;
        c.backgroundColor = Color.black;
    }

    // =================================================================
    //  formas das notas e botões (malhas com cor nos vértices)
    // =================================================================
    const int Seg = 60; // pontos do contorno (múltiplo de 10 por causa da estrela)

    Vector2 Outline(int i, NoteShape shape, float radius)
    {
        if (shape == NoteShape.Redondo)
        {
            float ang = i * Mathf.PI * 2f / Seg;
            return new Vector2(Mathf.Cos(ang) * radius, Mathf.Sin(ang) * radius);
        }
        if (shape == NoteShape.Estrela)
        {
            int perEdge = Seg / 10;
            int e = i / perEdge % 10;
            float t = (i % perEdge) / (float)perEdge;
            return Vector2.Lerp(StarCorner(e), StarCorner(e + 1), t);
        }
        float a = i * Mathf.PI * 2f / Seg;
        float c = Mathf.Cos(a), s = Mathf.Sin(a), ex = 2f / gemSquareness;
        return new Vector2(Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), ex) * gemWidth,
                           Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), ex) * gemDepth);
    }

    Vector2 StarCorner(int k)
    {
        float a = Mathf.PI / 2f + k * Mathf.PI / 5f;
        float r = (k % 2 == 0 ? 1f : starInnerRadius) * starSize;
        return new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r * starStretch);
    }

    // Cada anel vai da escala s0 (altura y0, cor c0) até s1 (y1, c1).
    // Os anéis são desenhados na ordem (lateral primeiro, centro por último).
    Mesh ShapeMesh(string name, NoteShape shape, float radius, params (float s0, float y0, Color c0, float s1, float y1, Color c1)[] rings)
    {
        var verts = new List<Vector3>();
        var cols = new List<Color>();
        var tris = new List<int>();

        foreach (var r in rings)
        {
            int b = verts.Count;
            for (int i = 0; i <= Seg; i++)
            {
                Vector2 o = Outline(i % Seg, shape, radius);
                float shade = 0.9f + 0.1f * Mathf.Clamp(o.y * 2f, -1f, 1f); // parte de trás um pouco mais clara
                verts.Add(new Vector3(o.x * r.s0, r.y0, o.y * r.s0)); cols.Add(Opaque(r.c0 * shade));
                verts.Add(new Vector3(o.x * r.s1, r.y1, o.y * r.s1)); cols.Add(Opaque(r.c1 * shade));
            }
            for (int i = 0; i < Seg; i++)
            {
                int k = b + i * 2;
                tris.Add(k); tris.Add(k + 1); tris.Add(k + 2);
                tris.Add(k + 1); tris.Add(k + 3); tris.Add(k + 2);
            }
        }

        var mesh = new Mesh { name = name };
        mesh.SetVertices(verts);
        mesh.SetColors(cols);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    Mesh BuildNoteMesh(Color c, NoteShape shape)
    {
        Color dark = new Color(0.07f, 0.07f, 0.08f);
        const float h = 0.05f; // notas planas

        if (shape == NoteShape.Redondo)
            return ShapeMesh("Nota", shape, noteRadius,
                (1.00f, 0f, c * 0.4f, 0.96f, h, c * 0.7f),                           // borda fina
                (0.96f, h, Color.Lerp(c, Color.white, 0.3f), 0.70f, h, c),           // corpo colorido
                (0.70f, h, Color.white, 0.54f, h, new Color(0.88f, 0.88f, 0.88f)),   // anel branco
                (0.54f, h, c * 0.5f, 0.44f, h, dark),                                // borda do centro
                (0.44f, h, dark, 0.0f, h + 0.005f, new Color(0.22f, 0.22f, 0.25f))); // centro

        if (shape == NoteShape.Estrela)
            return ShapeMesh("Estrela", shape, 0f,
                (1.00f, 0f, c * 0.4f, 0.96f, h, c * 0.7f),
                (0.96f, h, c, 0.70f, h, Color.Lerp(c, Color.white, 0.2f)),
                (0.70f, h, Color.white, 0.55f, h, Color.white),
                (0.55f, h, Color.Lerp(c, Color.white, 0.35f), 0.0f, h + 0.005f, Color.Lerp(c, Color.white, 0.85f)));

        return ShapeMesh("Gema", shape, 0f,
            (1.00f, 0f, c * 0.35f, 0.95f, h, c * 0.6f),
            (0.95f, h, Color.Lerp(c, Color.white, 0.35f), 0.72f, h, c),
            (0.72f, h, Color.white, 0.56f, h, new Color(0.85f, 0.85f, 0.85f)),
            (0.56f, h, c * 0.45f, 0.48f, h, dark),
            (0.48f, h, dark, 0.0f, h + 0.01f, new Color(0.2f, 0.2f, 0.22f)));
    }

    Mesh BuildStrikerMesh(Color c, bool pressed)
    {
        const float y = 0.01f;
        Color ring = pressed ? Color.Lerp(c, Color.white, 0.4f) : c * 0.85f;
        Color center = pressed ? Color.Lerp(c, Color.white, 0.2f) : new Color(0.05f, 0.05f, 0.06f);
        Color rim = new Color(0.12f, 0.12f, 0.12f), silver = new Color(0.75f, 0.75f, 0.78f);
        return ShapeMesh("Botao", NoteShape.Redondo, strikerRadius,
            (1.10f, y, rim, 1.00f, y, rim),
            (1.00f, y, ring, 0.78f, y, ring),
            (0.78f, y, silver, 0.64f, y, silver),
            (0.64f, y, center, 0.0f, y, center));
    }

    static Color Opaque(Color c) { c.a = 1f; return c; }

    // =================================================================
    //  texturas geradas por código
    // =================================================================
    Texture2D CircleTex(int size, System.Func<float, float, Color> f)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                Color c = r < 1f ? f(r, dy) : Color.clear;
                c.a *= Mathf.Clamp01((1f - r) * size * 0.5f); // borda suave
                px[y * size + x] = c;
            }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    // pistas temáticas (geradas uma vez e guardadas)
    readonly Dictionary<int, Texture2D> highwayCache = new Dictionary<int, Texture2D>();
    Texture2D HighwayTexFor(int region)
    {
        if (region < 0 || region > 4) region = -1;
        if (!highwayCache.TryGetValue(region, out Texture2D t)) { t = HighwayTex(region); highwayCache[region] = t; }
        return t;
    }

    Texture2D HighwayTex() => HighwayTex(-1);

    // estilo: -1 padrão, 0 Norte (madeira da floresta), 1 Nordeste (madeira clara de sanfona/forró),
    // 2 Centro-Oeste (terra vermelha do cerrado), 3 Sudeste (neon de cidade grande), 4 Sul (couro com costura)
    Texture2D HighwayTex(int style)
    {
        const int W = 256, H = 128;
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat };
        var px = new Color[W * H];
        float rail = 0.2f / HighwayWidth;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float u = (x + 0.5f) / W;
                float grain = Mathf.PerlinNoise(x * 0.05f, y * 0.4f) * 0.04f;          // "madeira"
                float vignette = 1f - Mathf.Pow(Mathf.Abs(u - 0.5f) * 2f, 3f) * 0.4f;  // centro mais claro
                Color c = new Color(0.07f + grain, 0.06f + grain, 0.1f + grain);
                switch (style)
                {
                    case 0: // Norte: madeira escura com veios esverdeados
                    {
                        float g = Mathf.PerlinNoise(x * 0.02f, y * 0.25f);
                        float vein = Mathf.Abs(Mathf.Sin((x * 0.11f + g * 6f) * 3.1f));
                        c = new Color(0.09f, 0.075f, 0.05f) * (0.8f + 0.4f * g) + new Color(0f, 0.035f, 0.01f) * (vein > 0.92f ? 1f : 0f);
                        break;
                    }
                    case 1: // Nordeste: tábuas de madeira mais quente, com emenda entre as tábuas
                    {
                        float g = Mathf.PerlinNoise(x * 0.04f, y * 0.6f);
                        float rings = Mathf.Sin(x * 0.35f + g * 8f) * 0.5f + 0.5f;
                        c = new Color(0.17f, 0.1f, 0.05f) * (0.75f + 0.35f * rings);
                        if (y % 64 == 0 || y % 64 == 1) c *= 0.55f;
                        break;
                    }
                    case 2: // Centro-Oeste: terra vermelha com pedrinhas
                    {
                        float g = Mathf.PerlinNoise(x * 0.09f, y * 0.09f);
                        float speck = Mathf.PerlinNoise(x * 0.9f + 7f, y * 0.9f + 3f);
                        c = new Color(0.16f, 0.07f, 0.04f) * (0.75f + 0.45f * g);
                        if (speck > 0.78f) c += new Color(0.06f, 0.05f, 0.03f);
                        break;
                    }
                    case 3: // Sudeste: preto com grade neon
                    {
                        c = new Color(0.035f, 0.03f, 0.06f);
                        if (y % 16 == 0) c += new Color(0.08f, 0.02f, 0.12f);
                        float diag = (x + y * 2) % 48;
                        if (diag < 1.2f) c += new Color(0.0f, 0.06f, 0.08f);
                        break;
                    }
                    case 4: // Sul: couro marrom (a costura vai perto dos trilhos)
                    {
                        float g = Mathf.PerlinNoise(x * 0.25f, y * 0.25f) * 0.6f + Mathf.PerlinNoise(x * 0.06f, y * 0.06f) * 0.4f;
                        c = new Color(0.13f, 0.075f, 0.045f) * (0.7f + 0.5f * g);
                        break;
                    }
                }
                c *= vignette;
                if (y % 32 == 0) c += style == 3 ? new Color(0.1f, 0.03f, 0.15f) : new Color(0.05f, 0.05f, 0.06f);   // trastes

                float inner = (u - rail) / (1f - 2f * rail) * laneCount;
                if (u > rail && u < 1f - rail && Mathf.Abs(inner - Mathf.Round(inner)) * (W / (float)laneCount) * (1f - 2f * rail) < 0.9f)
                    c = new Color(0.22f, 0.22f, 0.27f);                                 // divisória

                if (u < rail || u > 1f - rail) c = new Color(0.16f, 0.16f, 0.2f);
                // costura do couro (Sul) e linhas neon das bordas (Sudeste)
                float edge = Mathf.Min(u - rail, 1f - rail - u);
                if (style == 4 && edge > 0f && edge < 0.018f && edge > 0.009f && (y / 6) % 2 == 0) c = new Color(0.75f, 0.65f, 0.45f);
                if (style == 3 && edge > 0f && edge < 0.008f) c = new Color(0.1f, 0.7f, 0.9f);
                c.a = 1f;
                px[y * W + x] = c;
            }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    Texture2D FadeTex()
    {
        var tex = new Texture2D(2, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < 64; y++)
        {
            float a = Mathf.SmoothStep(0f, 1f, y / 63f);
            tex.SetPixel(0, y, new Color(0, 0, 0, a));
            tex.SetPixel(1, y, new Color(0, 0, 0, a));
        }
        tex.Apply();
        return tex;
    }

    Texture2D BackgroundTex()
    {
        const int H = 256;
        var tex = new Texture2D(4, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < H; y++)
        {
            float v = y / (H - 1f);
            float glow = Mathf.Exp(-Mathf.Pow((v - 0.36f) / 0.14f, 2f));     // faixa no horizonte
            Color c = new Color(0.02f, 0.01f, 0.04f) + new Color(0.25f, 0.06f, 0.35f) * glow;
            c.a = 1f;
            for (int x = 0; x < 4; x++) tex.SetPixel(x, y, c);
        }
        tex.Apply();
        return tex;
    }

    Texture2D BeamTex()
    {
        const int W = 64, H = 256;
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float v = y / (H - 1f);                       // 0 = baixo, 1 = topo (lâmpada)
                float half = Mathf.Lerp(0.5f, 0.06f, v);      // fino no topo, largo embaixo
                float d = Mathf.Abs((x + 0.5f) / W - 0.5f) / half;
                float a = Mathf.Clamp01(1f - d) * Mathf.Pow(v, 0.8f);
                tex.SetPixel(x, y, new Color(1, 1, 1, a * a));
            }
        tex.Apply();
        return tex;
    }

    Texture2D CrowdTex()
    {
        const int W = 1024, H = 96;
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[W * H];
        var rng = new System.Random(7);
        var people = new List<Vector4>(); // x, altura, raio da cabeça, braço levantado
        for (float x = 4; x < W; x += 9 + (float)rng.NextDouble() * 9)
            people.Add(new Vector4(x, 40 + (float)rng.NextDouble() * 22, 6 + (float)rng.NextDouble() * 3, rng.NextDouble() < 0.25 ? 1 : 0));

        Color body = new Color(0.03f, 0.015f, 0.05f, 1f);
        foreach (Vector4 p in people)
        {
            float headY = p.y, r = p.z;
            for (int y = 0; y < H; y++)
                for (int x = Mathf.Max(0, (int)(p.x - 20)); x < Mathf.Min(W, (int)(p.x + 20)); x++)
                {
                    float dx = x - p.x;
                    bool head = dx * dx + (y - headY) * (y - headY) < r * r;
                    bool torso = y < headY - r * 0.6f && Mathf.Abs(dx) < r * 1.6f + (headY - y) * 0.15f;
                    bool arm = p.w > 0 && y > headY - 4 && y < headY + 26 && Mathf.Abs(dx - r * 1.3f - (y - headY) * 0.15f) < 2.2f;
                    if (head || torso || arm) px[y * W + x] = body;
                }
        }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    Material Mat(Texture tex, Color color, int queue)
    {
        return new Material(shader) { mainTexture = tex, color = color, renderQueue = queue };
    }

    GameObject MakeQuad(string name, Material m, Transform parent)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = name;
        Destroy(go.GetComponent<Collider>());
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        if (parent != null) go.transform.SetParent(parent, false);
        return go;
    }

    // =================================================================
    //  chart
    // =================================================================
    void GenerateChart()
    {
        System.Random rng = new System.Random(randomSeed);
        float length = (music != null && music.clip != null) ? music.clip.length : autoChartLength;
        float beat = 60f / bpm;

        for (float t = beat * 2; t < length - 1f; t += beat)
        {
            int block = (int)(t / (beat * 16));
            int phrase = block % 3 == 1 ? block : -1;     // de vez em quando, uma frase de estrelas
            float sus = rng.NextDouble() < 0.1 ? beat * 2 : 0f;
            chart.Add(new NoteInfo(t, rng.Next(laneCount), sus, phrase));
            if (sus == 0f && rng.NextDouble() < 0.3)
                chart.Add(new NoteInfo(t + beat / 2f, rng.Next(laneCount), 0f, phrase));
            if (sus > 0f) t += beat;
        }
    }

    void BuildBeatsFromBpm()
    {
        float beat = 60f / bpm;
        int i = 0;
        for (float t = 0; t < songEnd + 2f; t += beat, i++)
        {
            beatTimes.Add(t);
            beatIsMeasure.Add(i % 4 == 0);
        }
    }

    double TickToSeconds(long tick)
    {
        double seconds = 0, bpmNow = tempos[0].Value;
        long lastTick = 0;
        foreach (var tp in tempos)
        {
            if (tp.Key > tick) break;
            seconds += (tp.Key - lastTick) / (double)resolution * 60.0 / bpmNow;
            lastTick = tp.Key;
            bpmNow = tp.Value;
        }
        return seconds + (tick - lastTick) / (double)resolution * 60.0 / bpmNow + chartOffset;
    }

    // Lê o formato .chart (Clone Hero / Moonscraper)
    List<NoteInfo> ParseChart(string text, string section)
    {
        var raw = new List<long[]>();          // {tick, fret, comprimento}
        var spPhrases = new List<long[]>();    // {tick, comprimento}
        var sectionTicks = new List<KeyValuePair<long, string>>();
        string current = "";
        long lastTick = 0;

        foreach (string rawLine in text.Split('\n'))
        {
            string line = rawLine.Trim().Trim('﻿');
            if (line.StartsWith("[")) { current = line.Trim('[', ']'); continue; }

            int eq = line.IndexOf('=');
            if (eq < 0) continue;
            string key = line.Substring(0, eq).Trim();
            string val = line.Substring(eq + 1).Trim();
            string[] v = val.Split(' ');

            if (current == "Song")
            {
                string q = val.Trim('"');
                if (key == "Resolution") resolution = int.Parse(v[0]);
                else if (key == "Offset") chartOffset = float.Parse(v[0], CultureInfo.InvariantCulture);
                else if (key == "Name") songName = q;
                else if (key == "Artist") songArtist = q;
                else if (key == "Charter") songCharter = q;
            }
            else if (current == "SyncTrack" && v[0] == "B")
            {
                tempos.Add(new KeyValuePair<long, double>(long.Parse(key), double.Parse(v[1], CultureInfo.InvariantCulture) / 1000.0));
            }
            else if (current == "Events" && v[0] == "E")
            {
                string ev = val.Substring(1).Trim().Trim('"');
                if (ev.StartsWith("section "))
                    sectionTicks.Add(new KeyValuePair<long, string>(long.Parse(key), ev.Substring(8).Replace('_', ' ')));
            }
            else if (current == section && v[0] == "N")
            {
                int fret = int.Parse(v[1]);
                long tick = long.Parse(key), len = long.Parse(v[2]);
                if (fret >= 0 && fret <= 4) raw.Add(new[] { tick, fret, len }); // 5,6,7 = flags/open
                lastTick = System.Math.Max(lastTick, tick + len);
            }
            else if (current == section && v[0] == "S" && v.Length >= 3 && v[1] == "2")
            {
                spPhrases.Add(new[] { long.Parse(key), long.Parse(v[2]) });
            }
        }

        if (tempos.Count == 0) tempos.Add(new KeyValuePair<long, double>(0, 120));
        tempos.Sort((a, b) => a.Key.CompareTo(b.Key));

        var result = new List<NoteInfo>();
        foreach (long[] n in raw)
        {
            double start = TickToSeconds(n[0]);
            double length = n[2] > resolution / 4 ? TickToSeconds(n[0] + n[2]) - start : 0.0; // ignora sustains minúsculos
            int phrase = -1;
            for (int p = 0; p < spPhrases.Count; p++)
                if (n[0] >= spPhrases[p][0] && n[0] < spPhrases[p][0] + spPhrases[p][1]) { phrase = p; break; }
            result.Add(new NoteInfo((float)start, (int)n[1], (float)length, phrase));
        }

        foreach (var s in sectionTicks)
            sections.Add(new KeyValuePair<float, string>((float)TickToSeconds(s.Key), s.Value));

        // linhas de batida seguindo o mapa de tempo
        for (long tick = 0, i = 0; tick <= lastTick + resolution * 8; tick += resolution, i++)
        {
            beatTimes.Add((float)TickToSeconds(tick));
            beatIsMeasure.Add(i % 4 == 0);
        }

        Debug.Log($"[RhythmGame] Chart carregado: {result.Count} notas, {spPhrases.Count} frases de Poder Estelar ({section})");
        if (result.Count == 0) Debug.LogWarning($"[RhythmGame] Nenhuma nota em [{section}] — tente outra dificuldade.");
        return result;
    }

    float LaneX(int lane) => (lane - (laneCount - 1) / 2f) * laneSpacing;

    // =================================================================
    //  teclado (novo e antigo)
    // =================================================================
    bool KeyDown(int lane)
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current[laneKeys[lane]].wasPressedThisFrame;
#else
        return Input.GetKeyDown(laneKeys[lane]);
#endif
    }

    bool KeyHeld(int lane)
    {
#if ENABLE_INPUT_SYSTEM
        return (Keyboard.current != null && Keyboard.current[laneKeys[lane]].isPressed) || GuitarHeld(lane);
#else
        return Input.GetKey(laneKeys[lane]) || GuitarHeld(lane);
#endif
    }

    // ---------------- guitarra / gamepad ----------------
    // Guitarra de Wii no PC (WiitarThing) e guitarras de Xbox 360 aparecem como controle de Xbox:
    // verde=A, vermelho=B, amarelo=Y, azul=X, laranja=LB, palheta=direcional cima/baixo, Poder Estelar=Back/Select
    bool GuitarHeld(int lane)
    {
        if (!useGuitar || lane > 4) return false;
#if ENABLE_INPUT_SYSTEM
        var gp = Gamepad.current;
        if (gp == null) return false;
        switch (lane)
        {
            case 0: return gp.buttonSouth.isPressed;
            case 1: return gp.buttonEast.isPressed;
            case 2: return gp.buttonNorth.isPressed;
            case 3: return gp.buttonWest.isPressed;
            default: return gp.leftShoulder.isPressed;
        }
#else
        KeyCode[] map = { KeyCode.JoystickButton0, KeyCode.JoystickButton1, KeyCode.JoystickButton3, KeyCode.JoystickButton2, KeyCode.JoystickButton4 };
        return Input.GetKey(map[lane]);
#endif
    }

    bool GuitarFretDown(int lane)
    {
        if (!useGuitar || lane > 4) return false;
#if ENABLE_INPUT_SYSTEM
        var gp = Gamepad.current;
        if (gp == null) return false;
        switch (lane)
        {
            case 0: return gp.buttonSouth.wasPressedThisFrame;
            case 1: return gp.buttonEast.wasPressedThisFrame;
            case 2: return gp.buttonNorth.wasPressedThisFrame;
            case 3: return gp.buttonWest.wasPressedThisFrame;
            default: return gp.leftShoulder.wasPressedThisFrame;
        }
#else
        KeyCode[] map = { KeyCode.JoystickButton0, KeyCode.JoystickButton1, KeyCode.JoystickButton3, KeyCode.JoystickButton2, KeyCode.JoystickButton4 };
        return Input.GetKeyDown(map[lane]);
#endif
    }

    bool GuitarStrum()
    {
#if ENABLE_INPUT_SYSTEM
        var gp = Gamepad.current;
        return useGuitar && gp != null && (gp.dpad.up.wasPressedThisFrame || gp.dpad.down.wasPressedThisFrame);
#else
        return false; // no Input Manager antigo o direcional não é botão: toca só apertando o traste
#endif
    }

    bool GuitarStarPower()
    {
#if ENABLE_INPUT_SYSTEM
        var gp = Gamepad.current;
        return useGuitar && gp != null && gp.selectButton.wasPressedThisFrame;
#else
        return useGuitar && Input.GetKeyDown(KeyCode.JoystickButton6);
#endif
    }

    // menus com a guitarra: verde = confirmar, vermelho = voltar, palheta = cima/baixo
#if ENABLE_INPUT_SYSTEM
    bool GpEnter() { var gp = Gamepad.current; return useGuitar && gp != null && (gp.buttonSouth.wasPressedThisFrame || gp.startButton.wasPressedThisFrame); }
    bool GpBack() { var gp = Gamepad.current; return useGuitar && gp != null && gp.buttonEast.wasPressedThisFrame; }
    bool GpUp() { var gp = Gamepad.current; return useGuitar && gp != null && gp.dpad.up.wasPressedThisFrame; }
    bool GpDown() { var gp = Gamepad.current; return useGuitar && gp != null && gp.dpad.down.wasPressedThisFrame; }
    bool GpLeft() { var gp = Gamepad.current; return useGuitar && gp != null && (gp.dpad.left.wasPressedThisFrame || gp.buttonWest.wasPressedThisFrame); }
    bool GpRight() { var gp = Gamepad.current; return useGuitar && gp != null && (gp.dpad.right.wasPressedThisFrame || gp.buttonNorth.wasPressedThisFrame); }
#else
    bool GpEnter() => useGuitar && (Input.GetKeyDown(KeyCode.JoystickButton0) || Input.GetKeyDown(KeyCode.JoystickButton7));
    bool GpBack() => useGuitar && Input.GetKeyDown(KeyCode.JoystickButton1);
    bool GpUp() => false;
    bool GpDown() => false;
    bool GpLeft() => useGuitar && Input.GetKeyDown(KeyCode.JoystickButton2);
    bool GpRight() => useGuitar && Input.GetKeyDown(KeyCode.JoystickButton3);
#endif

    bool StarPowerPressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current[starPowerKey].wasPressedThisFrame;
#else
        return Input.GetKeyDown(starPowerKey);
#endif
    }

    bool RestartPressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.R);
#endif
    }

    // =================================================================
    //  menu de músicas
    // =================================================================
    void LoadSongsFromResources()
    {
        // Assets/Resources/Musicas/lista.txt  ->  uma linha por música: Pasta;segundoDaPrevia;regiao
        // junta TODAS as listas (lista.txt, lista_extra.txt...), mesmo se uma atualização foi extraída numa
        // outra pasta Resources: a Unity junta as pastas Resources e aí podem existir duas "lista.txt".
        // A lista mais completa vem primeiro e as músicas repetidas são ignoradas.
        var lists = new List<TextAsset>();
        foreach (TextAsset ta in Resources.LoadAll<TextAsset>("Musicas"))
            if (ta != null && ta.name.ToLowerInvariant().StartsWith("lista")) lists.Add(ta);
        if (lists.Count == 0) return;
        lists.Sort((x, y) => y.text.Length.CompareTo(x.text.Length));
        var seen = new HashSet<string>();
        var lines = new List<string>();
        foreach (TextAsset ta in lists)
            foreach (string rawLine in ta.text.Split('\n'))
            {
                string l = rawLine.Trim().TrimStart('\uFEFF');
                if (l.Length == 0 || l.StartsWith("#")) continue;
                string key = l.Split(';')[0].Trim().ToLowerInvariant();
                if (seen.Add(key)) lines.Add(l);
            }
        foreach (string line in lines)
        {
            string[] parts = line.Split(';');
            string folder = "Musicas/" + parts[0].Trim() + "/";
            var e = new SongEntry
            {
                chart = Resources.Load<TextAsset>(folder + "notes.chart"),
                audio = Resources.Load<AudioClip>(folder + "song"),
                albumArt = Resources.Load<Texture2D>(folder + "album"),
                ficha = Resources.Load<TextAsset>(folder + "ficha"),
                scenery = Resources.Load<Texture2D>(folder + "cenario"),
                folder = parts[0].Trim()
            };
            if (parts.Length > 1) float.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out e.previewStart);
            if (parts.Length > 2) e.region = parts[2].Trim().ToLowerInvariant();
            if (e.chart == null) { Debug.LogWarning($"[RhythmGame] Não achei {folder}notes.chart.txt"); continue; }
            songs.Add(e);
        }
        Debug.Log($"[RhythmGame] {songs.Count} músicas carregadas de Resources/Musicas");
    }

    // lê só as informações da música e quantas notas tem cada dificuldade
    SongMeta ReadMeta(TextAsset chartAsset)
    {
        var m = new SongMeta();
        if (chartAsset == null) return m;
        string current = "";
        foreach (string rawLine in chartAsset.text.Split('\n'))
        {
            string line = rawLine.Trim().Trim('\uFEFF');
            if (line.StartsWith("[")) { current = line.Trim('[', ']'); continue; }
            int eq = line.IndexOf('=');
            if (eq < 0) continue;
            string key = line.Substring(0, eq).Trim();
            string val = line.Substring(eq + 1).Trim();
            if (current == "Song")
            {
                string q = val.Trim('"').Trim().TrimStart(',').Trim();
                if (key == "Name") m.name = q;
                else if (key == "Artist") m.artist = q;
                else if (key == "Album") m.album = q;
                else if (key == "Year") m.year = q;
                else if (key == "Charter") m.charter = q;
            }
            else if (current.EndsWith("Single") && val.StartsWith("N "))
            {
                string[] v = val.Split(' ');
                if (v.Length > 1 && int.TryParse(v[1], out int fret) && fret <= 4 &&
                    System.Enum.TryParse(current.Replace("Single", ""), out Difficulty d))
                    m.counts[d] = (m.counts.TryGetValue(d, out int c) ? c : 0) + 1;
            }
        }
        return m;
    }

    // ---------- mapa: carrega imagens das regiões e contornos (pra saber onde o mouse está) ----------
    void LoadMap()
    {
        TextAsset data = Resources.Load<TextAsset>("Mapa/regioes");
        if (data == null) return;
        mapShadow = Resources.Load<Texture2D>("Mapa/sombra");
        foreach (string rawLine in data.text.Split('\n'))
        {
            string[] parts = rawLine.Trim().Split('|');
            if (parts.Length < 3) continue;
            int r = System.Array.IndexOf(RegionIds, parts[0]);
            if (r < 0) continue;
            regionTex[r] = Resources.Load<Texture2D>("Mapa/" + parts[0]);
            regionLabel[r] = ParsePoint(parts[1]);
            regionPolys[r] = new List<Vector2[]>();
            for (int k = 2; k < parts.Length; k++)
            {
                string[] pts = parts[k].Split(' ');
                var ring = new Vector2[pts.Length];
                for (int q = 0; q < pts.Length; q++) ring[q] = ParsePoint(pts[q]);
                regionPolys[r].Add(ring);
            }
        }
        mapLoaded = regionTex[0] != null;

        // cartões culturais das regiões: Resources/Mapa/cultura.txt  ->  regiao|texto
        TextAsset cult = Resources.Load<TextAsset>("Mapa/cultura");
        if (cult != null)
            foreach (string rawLine in cult.text.Split('\n'))
            {
                string line = rawLine.Trim();
                int bar = line.IndexOf('|');
                if (bar < 0 || line.StartsWith("#")) continue;
                int r = System.Array.IndexOf(RegionIds, line.Substring(0, bar).Trim());
                if (r >= 0) regionCulture[r] = line.Substring(bar + 1).Trim().Replace("\\n", "\n");
            }

        // músicas de cada região (na ordem do lista.txt: a primeira é a principal)
        for (int i = 0; i < songs.Count; i++)
        {
            int r = System.Array.IndexOf(RegionIds, songs[i].region);
            if (r >= 0) regionSongs[r].Add(i);
        }
    }

    static Vector2 ParsePoint(string s)
    {
        string[] xy = s.Split(',');
        return new Vector2(float.Parse(xy[0], CultureInfo.InvariantCulture), float.Parse(xy[1], CultureInfo.InvariantCulture));
    }

    // ponto dentro do polígono (regra par/ímpar)
    static bool Inside(Vector2 p, Vector2[] poly)
    {
        bool inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            if ((poly[i].y > p.y) != (poly[j].y > p.y) &&
                p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                inside = !inside;
        return inside;
    }

    int RegionAt(Vector2 normalized)
    {
        for (int r = 0; r < 5; r++)
            if (regionPolys[r] != null)
                foreach (Vector2[] ring in regionPolys[r])
                    if (Inside(normalized, ring)) return r;
        return -1;
    }

    // índice da música que está selecionada agora (-1 = nenhuma)
    int CurrentSong => page == MenuPage.List ? menuCursor : page == MenuPage.Map ? RegionSong(regionCursor)
        : (page == MenuPage.Career || page == MenuPage.Dialogue) ? -1 : (songs.Count > 0 ? 0 : -1);   // carreira: sem música antes da fase

    void EnterMenu()
    {
        inMenu = true;
        if (boardRoot != null) boardRoot.gameObject.SetActive(false);
        bpm = 120f; songEnd = 100000f;
        BuildBeatsFromBpm();
        LoadMap();
        menuCursor = Mathf.Clamp(menuCursor, 0, songs.Count - 1);
        logoTex = Resources.Load<Texture2D>("UI/logo");
        demoNextTime = 1.0;
        page = goToMap ? (mapLoaded && !fromFreeMode ? MenuPage.Map : MenuPage.List) : MenuPage.Title;
        if (goToMap && careerMode && CareerAvailable) page = careerDlgShow >= 0 ? MenuPage.Dialogue : MenuPage.Career;   // volta pra turnê
        if (boardRoot != null) boardRoot.gameObject.SetActive(page == MenuPage.Title);
        if (page == MenuPage.Map && RegionSong(regionCursor) < 0) regionCursor = FirstRegionWithSong();
        if (page == MenuPage.Map) MapScenery();
        if (page == MenuPage.List) ListScenery();
        if (page == MenuPage.Career || page == MenuPage.Dialogue) CareerScenery();
        if (page == MenuPage.Dialogue) SetupDialogue();
        FixDifficulty(0);
        PlayPreview();
        SetupSigns();
    }

    int FirstRegionWithSong()
    {
        for (int r = 0; r < 5; r++) if (RegionSong(r) >= 0) return r;
        return 0;
    }

    // troca de tela com a transição (faixas verde, amarela e azul)
    void GoToPage(MenuPage p) => Transition(() => GoToPageNow(p));

    void GoToPageNow(MenuPage p)
    {
        if (page == MenuPage.Title && p != MenuPage.Title) ClearDemo();
        if (boardRoot != null) boardRoot.gameObject.SetActive(p == MenuPage.Title);
        if (p == MenuPage.Title) demoNextTime = menuClock + 1.0;
        page = p;
        if (p == MenuPage.Map && RegionSong(regionCursor) < 0) regionCursor = FirstRegionWithSong();
        if (p == MenuPage.Map) MapScenery(); else if (p == MenuPage.List) ListScenery();
        else if (p == MenuPage.Career || p == MenuPage.Dialogue) CareerScenery(); else SetScenery(null);
        FixDifficulty(0);
        PlayPreview();
    }

    // Modo Livre: o fundo mostra o cenário da música escolhida na lista
    void ListScenery()
    {
        if (menuCursor < 0 || menuCursor >= songs.Count) return;
        SongEntry e = songs[menuCursor];
        SetScenery(string.IsNullOrEmpty(e.region) ? "livre" : e.region, e.scenery);
    }

    void ListMove(int dir)
    {
        int n = songs.Count;
        if (n == 0) return;
        menuCursor = (menuCursor + dir + n) % n;
        FixDifficulty(1); PlayPreview(); ListScenery();
    }

    // no mapa, o fundo mostra o cenário da música escolhida (ou o da região)
    void MapScenery()
    {
        int si = RegionSong(regionCursor);
        SetScenery(RegionIds[regionCursor], si >= 0 ? songs[si].scenery : null);
    }

    void SelectRegion(int r)
    {
        if (r == regionCursor) return;
        regionCursor = r;
        MapScenery();
        FixDifficulty(1);
        PlayPreview();
    }

    void PlayPreview()
    {
        if (music == null) return;
        int si = CurrentSong;
        if (si < 0 || songs[si].audio == null) { music.Stop(); return; }
        SongEntry e = songs[si];
        if (music.isPlaying && music.clip == e.audio) return; // já está tocando
        music.Stop();
        music.clip = e.audio;
        music.loop = true;
        music.volume = 0f;
        music.Play();
        music.time = Mathf.Clamp(e.previewStart, 0f, Mathf.Max(0f, e.audio.length - 1f));
    }

    // garante que a dificuldade escolhida existe nessa música (dir = direção da busca)
    void FixDifficulty(int dir)
    {
        int si = CurrentSong;
        if (si < 0) return;
        var counts = metas[si].counts;
        if (counts.Count == 0) return;
        int d = (int)selectedDifficulty;
        for (int tries = 0; tries < 4 && !counts.ContainsKey((Difficulty)d); tries++)
            d = dir >= 0 ? (d + 1) % 4 : (d + 3) % 4;
        selectedDifficulty = (Difficulty)d;
    }

    void UpdateMenu()
    {
        menuClock += Time.deltaTime;
        UpdatePhoneFlashes();
        while (beatIndex < beatTimes.Count && beatTimes[beatIndex] < menuClock - 0.3f) beatIndex++;
        UpdateBeat(menuClock);
        UpdateStage(menuClock);

        if (music != null && music.isPlaying && music.volume < 0.6f * musicVolume) music.volume += Time.deltaTime * 0.6f; // fade-in

        if (rebinding) { UpdateRebind(); return; }
        bool enter = Pressed(kEnter) || Pressed(kEnter2) || GpEnter();
        switch (page)
        {
            case MenuPage.Title:
                DemoPlay(menuClock);
                if (enter) GoToPage(mapLoaded ? MenuPage.Mode : MenuPage.List);
                break;

            case MenuPage.Credits:
                creditsScroll += Time.deltaTime * (Pressed(kDown) || GpDown() ? 0f : 1f) * creditsSpeed;
                if (Pressed(kDown) || GpDown()) creditsScroll += 120f;
                if (Pressed(kUp) || GpUp()) creditsScroll = Mathf.Max(0f, creditsScroll - 120f);
                if (Pressed(kEsc) || GpBack() || enter) GoToPage(MenuPage.Title);
                break;

            case MenuPage.Mode:
                {
                    int lo = CareerAvailable ? 0 : 1;
                    if (Pressed(kRight) || Pressed(kDown) || GpRight() || GpDown()) modeCursor = modeCursor >= 2 ? lo : modeCursor + 1;
                    if (Pressed(kLeft) || Pressed(kUp) || GpLeft() || GpUp()) modeCursor = modeCursor <= lo ? 2 : modeCursor - 1;
                    if (modeCursor < lo) modeCursor = lo;
                    if (enter) ChooseMode(modeCursor);
                    if ((Pressed(kEsc) || GpBack())) GoToPage(MenuPage.Title);
                }
                break;

            case MenuPage.Career:
                UpdateCareerPage(enter);
                break;

            case MenuPage.Dialogue:
                UpdateDialoguePage(enter);
                break;

            case MenuPage.Map:
                if ((Pressed(kDown) || GpDown())) SelectRegion((regionCursor + 1) % 5);
                if ((Pressed(kUp) || GpUp())) SelectRegion((regionCursor + 4) % 5);
                if ((Pressed(kRight) || GpRight())) { selectedDifficulty = (Difficulty)(((int)selectedDifficulty + 1) % 4); FixDifficulty(1); }
                if ((Pressed(kLeft) || GpLeft())) { selectedDifficulty = (Difficulty)(((int)selectedDifficulty + 3) % 4); FixDifficulty(-1); }
                if (Pressed(kTab) && regionSongs[regionCursor].Count > 1)
                {
                    regionOption[regionCursor] = (regionOption[regionCursor] + 1) % regionSongs[regionCursor].Count;
                    FixDifficulty(1); PlayPreview(); MapScenery();
                }
                if (enter) StartSelected();
                if ((Pressed(kEsc) || GpBack())) GoToPage(MenuPage.Mode);
                break;

            case MenuPage.List:
                if ((Pressed(kDown) || GpDown())) ListMove(1);
                if ((Pressed(kUp) || GpUp())) ListMove(-1);
                if ((Pressed(kRight) || GpRight())) { selectedDifficulty = (Difficulty)(((int)selectedDifficulty + 1) % 4); FixDifficulty(1); }
                if ((Pressed(kLeft) || GpLeft())) { selectedDifficulty = (Difficulty)(((int)selectedDifficulty + 3) % 4); FixDifficulty(-1); }
                if (enter) StartSelected();
                if ((Pressed(kEsc) || GpBack())) GoToPage(mapLoaded ? MenuPage.Mode : MenuPage.Title);
                break;
        }
    }

    void ChooseMode(int i)
    {
        modeCursor = i;
        if (i == 0)
        {
            if (!CareerAvailable) return;
            careerMode = true;
            careerSel = Mathf.Min(CareerProg(), Career.Length - 1);
            GoToPage(MenuPage.Career);
        }
        else GoToPage(i == 1 ? MenuPage.Map : MenuPage.List);
    }

    void StartSelected()
    {
        int si = CurrentSong;
        if (si < 0) return;
        careerMode = false;
        selectedSong = si;
        goToMap = true;
        fromFreeMode = page == MenuPage.List && mapLoaded;
        ReloadScene();
    }

    void BackToMenu()
    {
        selectedSong = -1;
        goToMap = true;
        ReloadScene();
    }

    void ReloadScene()
    {
        Transition(() =>
        {
            Time.timeScale = 1f;
            wipeInPending = true;   // a cena nova termina a transição
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        });
    }

    static string FormatTime(float s) => $"{(int)(s / 60)}:{(int)(s % 60):00}";

    // ---------- desenho do menu ----------
    GUIStyle Style(int size, FontStyle fs = FontStyle.Bold, TextAnchor a = TextAnchor.MiddleLeft, float u = 1f)
        => new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(size * u), fontStyle = fs, alignment = a, wordWrap = true };

    void DrawMenu(float u)
    {
        switch (page)
        {
            case MenuPage.Title: DrawTitle(u); break;
            case MenuPage.Mode: DrawMode(u); break;
            case MenuPage.Credits: DrawCredits(u); break;
            case MenuPage.Map: DrawMap(u); break;
            case MenuPage.Career: DrawCareer(u); break;
            case MenuPage.Dialogue: DrawDialogue(u); break;
            default: DrawList(u); break;
        }
    }

    void DrawTitle(float u)
    {
        // escurece um pouco o topo pra destacar o logo
        for (int k = 0; k < 8; k++)
            Box(new Rect(0, k * 60 * u, Screen.width, 60 * u), new Color(0, 0, 0, 0.32f * (1f - k / 8f)));

        // logo (pula no ritmo e flutua)
        float bob = Mathf.Sin(Time.time * 1.6f) * 6f * u;
        float lw = 860f * u * (1f + beatPulse * 0.03f), lh = lw * 760f / 1600f;
        Rect logo = new Rect((Screen.width - lw) / 2f, 20 * u + bob, lw, lh);
        if (logoTex != null) GUI.DrawTexture(logo, logoTex);
        else Shadowed(logo, gameTitle, Style(120, FontStyle.Bold, TextAnchor.MiddleCenter, u), Color.white);

        Shadowed(new Rect(0, logo.yMax - 10 * u, Screen.width, 44 * u), "Toque as músicas de cada região do Brasil",
                 Style(30, FontStyle.Normal, TextAnchor.MiddleCenter, u), new Color(1f, 1f, 1f, 0.95f));

        // botão COMEÇAR
        float bw = 460 * u, bh = 100 * u;
        Rect btn = new Rect((Screen.width - bw) / 2f, Screen.height * 0.68f, bw, bh);
        Panel(new Rect(btn.x - 14 * u, btn.y - 14 * u, bw + 28 * u, bh + 28 * u), new Color(1f, 0.84f, 0f, 0.15f + 0.35f * beatPulse)); // brilho
        float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * 4f);
        if (RoundButton(btn, "COMEÇAR", new Color(0f, 0.62f * pulse, 0.24f), 50, u, new Color(1f, 0.84f, 0f)))
            GoToPage(mapLoaded ? MenuPage.Mode : MenuPage.List);

        Shadowed(new Rect(0, btn.yMax + 24 * u, Screen.width, 34 * u), "aperte ENTER ou clique",
                 Style(22, FontStyle.Normal, TextAnchor.MiddleCenter, u), new Color(1f, 1f, 1f, 0.5f + 0.4f * Mathf.Sin(Time.time * 3f)));

        // botão pra trocar as teclas (canto inferior direito)
        Rect kb = new Rect(Screen.width - 250 * u, Screen.height - 90 * u, 220 * u, 60 * u);
        if (!rebinding && RoundButton(kb, "TECLAS", new Color(0.2f, 0.3f, 0.6f), 22, u)) OpenRebind();
        Rect cb = new Rect(kb.x - 240 * u, kb.y, 220 * u, 60 * u);
        if (!rebinding && RoundButton(cb, "CRÉDITOS", new Color(0.45f, 0.2f, 0.6f), 22, u)) { creditsScroll = 0f; GoToPage(MenuPage.Credits); }
    }

    // ---------- demonstração no fundo da tela inicial (notas se tocando sozinhas) ----------
    void DemoPlay(float t)
    {
        float look = trackLength / noteSpeed;
        while (demoNextTime - t <= look)
        {
            if (demoNextTime > t) chart.Add(new NoteInfo((float)demoNextTime, demoRng.Next(laneCount)));
            demoNextTime += demoRng.NextDouble() < 0.6 ? 0.5 : 0.25;
        }
        ScrollHighway(t);
        UpdateBeatLines(t);
        SpawnNotes(t);
        foreach (ActiveNote n in active)
            if (!n.judged && n.info.time <= t)
            {
                n.judged = true;
                Destroy(n.gem.gameObject); n.gem = null;
                glowTimer[n.info.lane] = 0.25f;
                if (hitSparks) EmitSparks(n.info.lane, 12);
            }
        UpdateNotes(t);
        UpdateStrikersAndGlow();

        // câmera passeando devagar
        if (cam != null && autoSetupCamera)
        {
            cam.position = new Vector3(Mathf.Sin(t * 0.25f) * 0.7f, 3.8f + Mathf.Sin(t * 0.4f) * 0.15f, -4.5f);
            cam.LookAt(new Vector3(0f, 0f, 7f));
        }
    }

    void ClearDemo()
    {
        foreach (ActiveNote n in active)
        {
            if (n.gem != null) Destroy(n.gem.gameObject);
            if (n.tail != null) Destroy(n.tail.gameObject);
        }
        active.Clear();
        chart.Clear();
        nextIndex = 0;
        if (cam != null && autoSetupCamera) SetupCamera();
    }

    void DrawMap(float u)
    {
        Box(new Rect(0, 0, Screen.width, Screen.height), new Color(0.02f, 0.01f, 0.05f, 0.55f));
        Shadowed(new Rect(60 * u, 30 * u, 1200 * u, 70 * u), "Escolha a região", Style(54, FontStyle.Bold, TextAnchor.MiddleLeft, u), Color.white);

        // área do mapa (quadrada)
        float size = Mathf.Min(Screen.height - 150 * u, Screen.width - 820 * u);
        Rect map = new Rect(60 * u + Mathf.Max(0f, (Screen.width - 820 * u - size) / 2f), 115 * u, size, size);

        // mouse em cima de qual região?
        Event ev = Event.current;
        hoverRegion = -1;
        if (map.Contains(ev.mousePosition))
            hoverRegion = RegionAt(new Vector2((ev.mousePosition.x - map.x) / map.width, (ev.mousePosition.y - map.y) / map.height));
        if (ev.type == EventType.MouseDown && ev.button == 0 && hoverRegion >= 0)
        {
            if (hoverRegion == regionCursor && RegionSong(hoverRegion) >= 0) StartSelected(); // 2º clique joga
            else SelectRegion(hoverRegion);
            ev.Use();
        }

        // sombra do Brasil
        if (mapShadow != null)
            Tex(new Rect(map.x + 10 * u, map.y + 14 * u, map.width, map.height), mapShadow, new Color(0, 0, 0, 0.85f));

        // regiões em relevo (3D): cada uma tem "laterais" escuras e a escolhida sobe do mapa.
        // Desenha primeiro as outras e por último a escolhida, pra ela ficar por cima.
        for (int pass = 0; pass < 2; pass++)
        for (int r = 0; r < 5; r++)
        {
            if (regionTex[r] == null) continue;
            if ((pass == 0) == (r == regionCursor)) continue;
            bool has = RegionSong(r) >= 0, sel = r == regionCursor, hov = r == hoverRegion;
            Color c = has ? RegionColors[r] : new Color(0.32f, 0.32f, 0.38f);
            if (sel) c = Color.Lerp(c, Color.white, 0.15f + 0.2f * beatPulse);
            else if (hov) c = Color.Lerp(c, Color.white, 0.25f);
            else if (has) c *= 0.8f;
            c.a = 1f;

            // a região escolhida "salta" um pouco do mapa
            float grow = sel ? 1.035f + beatPulse * 0.01f : hov ? 1.015f : 1f;
            Vector2 pivot = new Vector2(map.x + regionLabel[r].x * map.width, map.y + regionLabel[r].y * map.height);
            Rect rr = new Rect(pivot.x - (pivot.x - map.x) * grow, pivot.y - (pivot.y - map.y) * grow, map.width * grow, map.height * grow);
            float depth = (sel ? 24f : hov ? 15f : 10f) * u * (has ? 1f : 0.6f);
            float lift = sel ? (10f + beatPulse * 4f) * u : hov ? 4f * u : 0f;
            if (sel) Tex(new Rect(rr.x + 10 * u, rr.y + depth + 6 * u, rr.width, rr.height), regionTex[r], new Color(0, 0, 0, 0.55f));   // sombra no "chão"
            rr.y -= lift;
            Color sideC = new Color(c.r * 0.35f, c.g * 0.35f, c.b * 0.35f, 1f);
            float step = Mathf.Max(1.5f, 2f * u);
            for (float k = depth; k > 0f; k -= step)
                Tex(new Rect(rr.x, rr.y + k, rr.width, rr.height), regionTex[r], Color.Lerp(sideC * 0.55f + new Color(0, 0, 0, 0.45f), sideC, 1f - k / depth));
            Tex(rr, regionTex[r], c);
            if (sel) Tex(new Rect(rr.x, rr.y - 1.5f * u, rr.width, rr.height), regionTex[r], new Color(1f, 1f, 1f, 0.12f + 0.1f * beatPulse));   // brilho na borda de cima
        }

        // nomes das regiões
        for (int r = 0; r < 5; r++)
        {
            Vector2 lp = new Vector2(map.x + regionLabel[r].x * map.width, map.y + regionLabel[r].y * map.height);
            bool has = RegionSong(r) >= 0;
            int count = regionSongs[r].Count;
            string songLabel = !has ? "em breve" : "♪ " + metas[RegionSong(r)].name + (count > 1 ? $"  (+{count - 1})" : "");
            Shadowed(new Rect(lp.x - 150 * u, lp.y - 22 * u, 300 * u, 40 * u), RegionNames[r].ToUpper(),
                     Style(r == regionCursor ? 30 : 24, FontStyle.Bold, TextAnchor.MiddleCenter, u), Color.white);
            Shadowed(new Rect(lp.x - 170 * u, lp.y + 14 * u, 340 * u, 30 * u), songLabel,
                     Style(18, has ? FontStyle.Normal : FontStyle.Italic, TextAnchor.MiddleCenter, u), has ? new Color(1f, 0.92f, 0.6f) : new Color(0.75f, 0.75f, 0.8f));
        }

        // painel da direita
        float pw = 640 * u, pxp = Screen.width - 60 * u - pw, pyp = 115 * u, ph = Screen.height - 200 * u;
        Color rc = RegionColors[regionCursor];
        Panel(new Rect(pxp - 3 * u, pyp - 3 * u, pw + 6 * u, ph + 6 * u), new Color(rc.r, rc.g, rc.b, 0.8f));
        Panel(new Rect(pxp, pyp, pw, ph), new Color(0.05f, 0.05f, 0.09f, 0.95f));
        Shadowed(new Rect(pxp, pyp + 20 * u, pw, 60 * u), "Região " + RegionNames[regionCursor], Style(44, FontStyle.Bold, TextAnchor.MiddleCenter, u), rc);

        float top = pyp + 90 * u;

        // cartão cultural da região
        if (!string.IsNullOrEmpty(regionCulture[regionCursor]))
        {
            Rect cr = new Rect(pxp + 24 * u, top, pw - 48 * u, 128 * u);
            Panel(cr, new Color(rc.r * 0.25f, rc.g * 0.25f, rc.b * 0.25f, 0.9f));
            var cs = Style(17, FontStyle.Normal, TextAnchor.MiddleLeft, u);
            cs.richText = true;
            Shadowed(new Rect(cr.x + 16 * u, cr.y + 6 * u, cr.width - 32 * u, cr.height - 12 * u), regionCulture[regionCursor], cs, new Color(0.95f, 0.95f, 0.95f));
            top += 140 * u;
        }

        // se a região tem mais de uma música, o jogador escolhe a opção
        List<int> opts = regionSongs[regionCursor];
        if (opts.Count > 1)
        {
            float ow = (pw - 60 * u - (opts.Count - 1) * 10 * u) / opts.Count;
            for (int k = 0; k < opts.Count; k++)
            {
                Rect orr = new Rect(pxp + 30 * u + k * (ow + 10 * u), top, ow, 44 * u);
                bool on = regionOption[regionCursor] % opts.Count == k;
                Color oc = on ? rc : new Color(0.18f, 0.18f, 0.24f);
                if (RoundButton(orr, (k == 0 ? "★ " : "") + metas[opts[k]].name, oc, 18, u) && !on)
                {
                    regionOption[regionCursor] = k; FixDifficulty(1); PlayPreview(); MapScenery();
                }
            }
            Shadowed(new Rect(pxp, top + 48 * u, pw, 26 * u), "TAB troca a música desta região", Style(16, FontStyle.Normal, TextAnchor.MiddleCenter, u), new Color(0.7f, 0.7f, 0.75f));
            top += 80 * u;
        }

        int si = RegionSong(regionCursor);
        if (si < 0)
        {
            Shadowed(new Rect(pxp + 40 * u, top + 60 * u, pw - 80 * u, 200 * u), "Ainda não tem música nesta região.\nEscolha outra no mapa!",
                     Style(28, FontStyle.Italic, TextAnchor.MiddleCenter, u), new Color(0.8f, 0.8f, 0.85f));
        }
        else
        {
            DrawSongPanel(si, new Rect(pxp, top, pw, ph - (top - pyp)), u);
        }

        Shadowed(new Rect(60 * u, Screen.height - 60 * u, Screen.width, 40 * u),
                 "clique na região  •  ↑ ↓ trocar região  •  TAB outra música  •  ← → dificuldade  •  ENTER jogar  •  ESC voltar",
                 Style(20, FontStyle.Normal, TextAnchor.MiddleLeft, u), new Color(0.8f, 0.8f, 0.85f));
    }

    // =================================================================
    //  créditos (rolando de baixo pra cima)
    // =================================================================
    [Header("Créditos")]
    [Tooltip("Nome — função de cada pessoa do grupo")]
    public string[] creditsTeam =
    {
        "Enrico|Líder do projeto",
        "Diogo|Co-líder",
        "Nicolas|Desenvolvimento (programação e mecânica)",
        "Maurício|UI/UX Design"
    };
    public string creditsInstitution = "UNIFOR — Universidade de Fortaleza";
    public float creditsSpeed = 55f;
    float creditsScroll;

    void DrawCredits(float u)
    {
        Box(new Rect(0, 0, Screen.width, Screen.height), new Color(0.02f, 0.01f, 0.05f, 0.72f));
        Color gold = new Color(1f, 0.84f, 0f), soft = new Color(0.82f, 0.82f, 0.88f);

        // monta as linhas: (tipo, texto, texto2)  tipo: L logo, H título, P pessoa, S música, T texto, G espaço
        var lines = new List<string[]>();
        lines.Add(new[] { "G", "" });
        lines.Add(new[] { "L", "" });
        lines.Add(new[] { "T", "Um jogo de ritmo sobre a música brasileira" });
        lines.Add(new[] { "G", "" });
        lines.Add(new[] { "H", "EQUIPE" });
        foreach (string p in creditsTeam)
        {
            string[] parts = p.Split('|');
            lines.Add(new[] { "P", parts[0].Trim(), parts.Length > 1 ? parts[1].Trim() : "" });
        }
        lines.Add(new[] { "G", "" });
        lines.Add(new[] { "H", "MÚSICAS" });
        for (int i = 0; i < metas.Count; i++)
        {
            int r = System.Array.IndexOf(RegionIds, songs[i].region);
            string reg = r >= 0 ? RegionNames[r] : "Internacional";
            lines.Add(new[] { "S", metas[i].name + "  —  " + metas[i].artist, reg + (metas[i].charter != "" ? "   •   chart: " + metas[i].charter : "") });
        }
        lines.Add(new[] { "G", "" });
        lines.Add(new[] { "H", "FERRAMENTAS" });
        lines.Add(new[] { "T", "Unity 6  •  C#" });
        lines.Add(new[] { "T", "Fonte Russo One, de Jovanny Lemonad" });
        lines.Add(new[] { "T", "Charts feitos pela comunidade do Clone Hero" });
        lines.Add(new[] { "T", "Palco, plateia, banda, cenários e efeitos gerados por código" });
        lines.Add(new[] { "G", "" });
        lines.Add(new[] { "H", "AGRADECIMENTOS" });
        lines.Add(new[] { "T", "Professores e colegas da UNIFOR" });
        lines.Add(new[] { "T", "Comunidade do Clone Hero" });
        lines.Add(new[] { "T", "Todos os artistas brasileiros que fazem parte do jogo" });
        lines.Add(new[] { "G", "" });
        lines.Add(new[] { "T", creditsInstitution + "  •  2026" });
        lines.Add(new[] { "G", "" });
        lines.Add(new[] { "E", "Obrigado por jogar!" });

        // altura total (pra recomeçar quando acabar)
        float total = 0f;
        foreach (var l in lines) total += LineHeight(l[0], u);
        float y0 = Screen.height - creditsScroll * u;
        if (y0 + total < -40 * u) { creditsScroll = 0f; y0 = Screen.height; }

        float y = y0, cx = Screen.width / 2f, w = Mathf.Min(1400 * u, Screen.width - 80 * u);
        foreach (var l in lines)
        {
            float h = LineHeight(l[0], u);
            if (y + h > -50 * u && y < Screen.height + 50 * u)
            {
                // some suavemente nas bordas de cima e de baixo
                float a = Mathf.Clamp01(Mathf.Min(y + h, Screen.height - y) / (140 * u));
                Rect r = new Rect(cx - w / 2f, y, w, h);
                switch (l[0])
                {
                    case "L":
                        if (logoTex != null)
                        {
                            float lw = 700 * u, lh = lw * 760f / 1600f;
                            Tex(new Rect(cx - lw / 2f, y, lw, lh), logoTex, new Color(1, 1, 1, a));
                        }
                        else Shadowed(r, gameTitle, Style(90, FontStyle.Bold, TextAnchor.MiddleCenter, u), new Color(1, 1, 1, a));
                        break;
                    case "H":
                        Shadowed(new Rect(r.x, r.y + 10 * u, r.width, 50 * u), l[1], Style(38, FontStyle.Bold, TextAnchor.MiddleCenter, u), new Color(gold.r, gold.g, gold.b, a));
                        Box(new Rect(cx - 90 * u, r.y + 64 * u, 180 * u, 3 * u), new Color(gold.r, gold.g, gold.b, 0.7f * a));
                        break;
                    case "P":
                        Shadowed(new Rect(r.x, r.y, r.width, 46 * u), l[1], Style(36, FontStyle.Bold, TextAnchor.MiddleCenter, u), new Color(1, 1, 1, a));
                        Shadowed(new Rect(r.x, r.y + 44 * u, r.width, 32 * u), l[2], Style(22, FontStyle.Normal, TextAnchor.MiddleCenter, u), new Color(soft.r, soft.g, soft.b, a));
                        break;
                    case "S":
                        Shadowed(new Rect(r.x, r.y, r.width, 38 * u), l[1], Style(26, FontStyle.Bold, TextAnchor.MiddleCenter, u), new Color(1, 1, 1, a));
                        Shadowed(new Rect(r.x, r.y + 36 * u, r.width, 28 * u), l[2], Style(18, FontStyle.Normal, TextAnchor.MiddleCenter, u), new Color(1f, 0.85f, 0.4f, a));
                        break;
                    case "E":
                        Shadowed(r, l[1], Style(48, FontStyle.Bold, TextAnchor.MiddleCenter, u), new Color(gold.r, gold.g, gold.b, a));
                        break;
                    case "T":
                        Shadowed(r, l[1], Style(24, FontStyle.Normal, TextAnchor.MiddleCenter, u), new Color(soft.r, soft.g, soft.b, a));
                        break;
                }
            }
            y += h;
        }

        Rect back = new Rect(40 * u, Screen.height - 90 * u, 220 * u, 60 * u);
        if (RoundButton(back, "VOLTAR  [ESC]", new Color(0.2f, 0.3f, 0.6f), 20, u)) GoToPage(MenuPage.Title);
        Shadowed(new Rect(0, Screen.height - 50 * u, Screen.width - 40 * u, 40 * u), "↑ ↓ rolar   •   ESC voltar",
                 Style(18, FontStyle.Normal, TextAnchor.MiddleRight, u), new Color(0.75f, 0.75f, 0.8f));
    }

    static float LineHeight(string type, float u)
    {
        switch (type)
        {
            case "L": return 360 * u;
            case "H": return 90 * u;
            case "P": return 92 * u;
            case "S": return 78 * u;
            case "E": return 90 * u;
            case "G": return 70 * u;
            default: return 40 * u;
        }
    }

    // ---------- depois do COMEÇAR: escolher entre o mapa do Brasil e a lista de músicas ----------
    void DrawMode(float u)
    {
        Box(new Rect(0, 0, Screen.width, Screen.height), new Color(0.02f, 0.01f, 0.05f, 0.55f));
        Shadowed(new Rect(0, 60 * u, Screen.width, 80 * u), "Como você quer jogar?", Style(56, FontStyle.Bold, TextAnchor.MiddleCenter, u), Color.white);

        float gap = 44 * u;
        float cw = Mathf.Min(560 * u, (Screen.width - 120 * u - 2 * gap) / 3f), ch = 640 * u;
        float x0 = (Screen.width - (3 * cw + 2 * gap)) / 2f, y0 = 190 * u;
        string[] titles = { "MODO CARREIRA", "MAPA DO BRASIL", "LISTA DE MÚSICAS" };
        int prog = CareerAvailable ? CareerProg() : 0;
        string careerSub = prog == 0 ? "A história da banda: da garagem em Fortaleza\naté o palco do Festival Rock in Brazil"
                         : prog >= Career.Length ? "História completa!  " + CareerFans().ToString("N0") + " fãs"
                         : Career[prog].chapter + ": " + Career[prog].title + "\n" + CareerFans().ToString("N0") + " fãs conquistados";
        string[] subs = { careerSub, "Escolha uma região e toque as músicas de lá,\ncom ficha cultural de cada uma",
                          "Todas as músicas numa lista,\nas do Brasil e as de fora" };
        Color[] cols = { new Color(0.75f, 0.42f, 0.05f), new Color(0.1f, 0.6f, 0.3f), new Color(0.45f, 0.2f, 0.7f) };
        Color gold = new Color(1f, 0.84f, 0f);

        for (int i = 0; i < 3; i++)
        {
            bool avail = i != 0 || CareerAvailable;
            bool sel = i == modeCursor && avail;
            float lift = sel ? 10 * u + beatPulse * 4 * u : 0f;
            Rect card = new Rect(x0 + i * (cw + gap), y0 - lift, cw, ch);
            if (sel) Panel(new Rect(card.x - 5 * u, card.y - 5 * u, cw + 10 * u, ch + 10 * u), gold);
            Panel(card, sel ? new Color(0.09f, 0.08f, 0.14f, 0.97f) : new Color(0.05f, 0.05f, 0.09f, 0.9f));

            // ilustração
            float picH = Mathf.Min(370 * u, cw - 60 * u);
            Rect pic = new Rect(card.x + 30 * u, card.y + 30 * u, cw - 60 * u, picH);
            if (i == 0)
            {
                // a banda: retratos dos quatro e a van embaixo
                string[] band = { "Lia", "Você", "Tonhão", "Kadu" };
                float ps = pic.width / 4f;
                for (int k = 0; k < 4; k++)
                {
                    float bob = Mathf.Sin(Time.time * 2.2f + k * 1.3f) * 4f * u + (sel ? beatPulse * 4f * u : 0f);
                    Texture2D bt = Bust(band[k]);
                    float bh2 = ps * 1.35f, bw2 = bh2 * bt.width / Mathf.Max(1f, bt.height);
                    Tex(new Rect(pic.x + k * ps + (ps - bw2) / 2f, pic.y + 10 * u + (k % 2) * 26 * u - bob, bw2, bh2), bt, sel ? Color.white : new Color(0.7f, 0.7f, 0.7f));
                }
                float vw = pic.width * 0.62f;
                DrawVan(new Rect(pic.center.x - vw / 2f, pic.yMax - vw * 0.55f, vw, vw * 0.5f), u);
                if (!avail) Shadowed(pic, "precisa da pasta Mapa e das músicas", Style(20, FontStyle.Bold, TextAnchor.MiddleCenter, u), new Color(1f, 0.5f, 0.5f));
            }
            else if (i == 1)
            {
                float sz = pic.height;
                Rect m = new Rect(pic.x + (pic.width - sz) / 2f, pic.y, sz, sz);
                if (mapShadow != null) Tex(new Rect(m.x + 6 * u, m.y + 8 * u, sz, sz), mapShadow, new Color(0, 0, 0, 0.8f));
                for (int r = 0; r < 5; r++)
                    if (regionTex[r] != null)
                    {
                        Color c = regionSongs[r].Count > 0 ? RegionColors[r] : new Color(0.32f, 0.32f, 0.38f);
                        Tex(m, regionTex[r], sel ? c : c * 0.75f + new Color(0, 0, 0, 0.25f));
                    }
            }
            else
            {
                // capas das músicas em leque
                int shown = Mathf.Min(songs.Count, 5);
                float art = Mathf.Min(200 * u, pic.width * 0.42f);
                for (int k = 0; k < shown; k++)
                {
                    int idx = (k * Mathf.Max(1, songs.Count / shown)) % songs.Count;
                    float t = shown == 1 ? 0.5f : k / (float)(shown - 1);
                    Rect ar = new Rect(pic.x + t * (pic.width - art), pic.y + 40 * u + Mathf.Abs(t - 0.5f) * 90 * u, art, art);
                    Box(new Rect(ar.x + 6 * u, ar.y + 8 * u, art, art), new Color(0, 0, 0, 0.6f));
                    if (songs[idx].albumArt != null) Tex(ar, songs[idx].albumArt, sel ? Color.white : new Color(0.75f, 0.75f, 0.75f));
                    else Box(ar, new Color(0.2f, 0.2f, 0.3f));
                }
                Shadowed(new Rect(pic.x, pic.yMax - 50 * u, pic.width, 40 * u), songs.Count + " músicas",
                         Style(26, FontStyle.Bold, TextAnchor.MiddleCenter, u), gold);
            }

            Shadowed(new Rect(card.x, card.y + 420 * u, cw, 60 * u), titles[i], Style(36, FontStyle.Bold, TextAnchor.MiddleCenter, u), avail ? Color.white : new Color(0.5f, 0.5f, 0.55f));
            Shadowed(new Rect(card.x + 24 * u, card.y + 478 * u, cw - 48 * u, 70 * u), subs[i], Style(19, FontStyle.Normal, TextAnchor.MiddleCenter, u), new Color(0.8f, 0.8f, 0.85f));
            Rect btn = new Rect(card.x + 70 * u, card.yMax - 84 * u, cw - 140 * u, 60 * u);
            string bl = i == 0 ? (prog == 0 ? "COMEÇAR" : prog >= Career.Length ? "REJOGAR" : "CONTINUAR") : "ESCOLHER";
            bool go = avail && RoundButton(btn, bl, sel ? cols[i] : cols[i] * 0.55f + new Color(0, 0, 0, 0.45f), 26, u, sel ? gold : (Color?)null);
            bool click = avail && GUI.Button(card, GUIContent.none, GUIStyle.none);
            if (go || click) ChooseMode(i);
        }

        Shadowed(new Rect(0, Screen.height - 60 * u, Screen.width, 40 * u), "← → escolher  •  ENTER confirmar  •  ESC voltar",
                 Style(20, FontStyle.Normal, TextAnchor.MiddleCenter, u), new Color(0.8f, 0.8f, 0.85f));
    }

    // capa, nome, dificuldade e botão de jogar
    void DrawSongPanel(int si, Rect area, float u)
    {
        SongEntry e = songs[si];
        SongMeta sm = metas[si];
        float art = Mathf.Min(320 * u, area.height * 0.4f);
        Rect artRect = new Rect(area.x + (area.width - art) / 2f, area.y + 10 * u, art, art);
        float bump = 1f + beatPulse * 0.02f;
        artRect = new Rect(artRect.center.x - art * bump / 2f, artRect.center.y - art * bump / 2f, art * bump, art * bump);
        if (e.albumArt != null) GUI.DrawTexture(artRect, e.albumArt);
        else Box(artRect, new Color(0.15f, 0.15f, 0.2f));

        float iy = area.y + 10 * u + art + 20 * u;
        Shadowed(new Rect(area.x, iy, area.width, 50 * u), sm.name, Style(34, FontStyle.Bold, TextAnchor.MiddleCenter, u), Color.white);
        Shadowed(new Rect(area.x, iy + 44 * u, area.width, 36 * u), sm.artist, Style(26, FontStyle.Normal, TextAnchor.MiddleCenter, u), new Color(1f, 0.85f, 0.4f));
        string extra = (e.audio != null ? FormatTime(e.audio.length) : "") + (sm.year != "" ? "  •  " + sm.year : "") + (sm.charter != "" ? "  •  chart: " + sm.charter : "");
        Shadowed(new Rect(area.x, iy + 80 * u, area.width, 30 * u), extra, Style(20, FontStyle.Normal, TextAnchor.MiddleCenter, u), new Color(0.75f, 0.75f, 0.8f));

        // dificuldade
        float dy = iy + 125 * u, dw = 135 * u, dgap = 10 * u, dx0 = area.x + (area.width - (4 * dw + 3 * dgap)) / 2f;
        for (int d = 0; d < 4; d++)
        {
            bool has = sm.counts.ContainsKey((Difficulty)d) || sm.counts.Count == 0;
            bool on = (int)selectedDifficulty == d;
            Rect r = new Rect(dx0 + d * (dw + dgap), dy, dw, 50 * u);
            Color dc = DiffColors[d];
            if (!has)
            {
                Panel(r, new Color(0.15f, 0.15f, 0.15f, 0.6f));
                Shadowed(r, DiffNames[d], Style(22, FontStyle.Bold, TextAnchor.MiddleCenter, u), new Color(0.5f, 0.5f, 0.5f));
            }
            else if (RoundButton(r, DiffNames[d], on ? dc : new Color(dc.r * 0.3f, dc.g * 0.3f, dc.b * 0.3f, 1f), 22, u, on ? Color.white : (Color?)null))
                selectedDifficulty = (Difficulty)d;
        }
        if (sm.counts.TryGetValue(selectedDifficulty, out int nc))
            Shadowed(new Rect(area.x, dy + 56 * u, area.width, 30 * u), $"{nc} notas", Style(20, FontStyle.Normal, TextAnchor.MiddleCenter, u), new Color(0.8f, 0.8f, 0.85f));

        // botão jogar
        Rect play = new Rect(area.x + 60 * u, area.yMax - 100 * u, area.width - 120 * u, 70 * u);
        float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * 4f);
        if (RoundButton(play, "▶  JOGAR", new Color(0f, 0.62f * pulse, 0.24f), 34, u, new Color(1f, 0.84f, 0f))) StartSelected();
    }

    // Modo Livre: lista com todas as músicas (do mapa e de fora do Brasil).
    // Também é a tela usada se a pasta Resources/Mapa não existir.
    void DrawList(float u)
    {
        Box(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.5f));
        Shadowed(new Rect(80 * u, 30 * u, 1200 * u, 80 * u), "Lista de músicas", Style(56, FontStyle.Bold, TextAnchor.MiddleLeft, u), Color.white);
        if (mapLoaded)
            Shadowed(new Rect(80 * u, 100 * u, 1200 * u, 34 * u), "todas as músicas, do Brasil e de fora", Style(22, FontStyle.Normal, TextAnchor.MiddleLeft, u), new Color(0.8f, 0.8f, 0.85f));

        float cardW = 860 * u, cardH = 92 * u, gap = 12 * u, x0 = 80 * u, y0 = 160 * u;
        float listBottom = Screen.height - 80 * u;
        int visible = Mathf.Max(1, (int)((listBottom - y0 + gap) / (cardH + gap)));
        int n = songs.Count;

        // rolagem: mantém a música escolhida sempre visível
        if (menuCursor < listTop) listTop = menuCursor;
        if (menuCursor >= listTop + visible) listTop = menuCursor - visible + 1;
        listTop = Mathf.Clamp(listTop, 0, Mathf.Max(0, n - visible));
        Event ev = Event.current;
        if (ev.type == EventType.ScrollWheel)
        {
            listTop = Mathf.Clamp(listTop + (ev.delta.y > 0 ? 1 : -1), 0, Mathf.Max(0, n - visible));
            ev.Use();
        }

        for (int i = listTop; i < n && i < listTop + visible; i++)
        {
            bool sel = i == menuCursor;
            Rect card = new Rect(x0 + (sel ? 20 * u : 0f), y0 + (i - listTop) * (cardH + gap), cardW, cardH);
            int r = System.Array.IndexOf(RegionIds, songs[i].region);
            Color accent = r >= 0 ? RegionColors[r] : new Color(0.75f, 0.75f, 0.8f);
            if (sel) Panel(new Rect(card.x - 4 * u, card.y - 4 * u, card.width + 8 * u, card.height + 8 * u), new Color(accent.r, accent.g, accent.b, 0.6f + 0.35f * beatPulse));
            Panel(card, sel ? new Color(0.12f, 0.1f, 0.18f, 0.96f) : new Color(0.06f, 0.06f, 0.1f, 0.88f));
            float tx = card.x + 16 * u;
            if (songs[i].albumArt != null) { GUI.DrawTexture(new Rect(tx, card.y + 8 * u, 76 * u, 76 * u), songs[i].albumArt); tx += 92 * u; }

            // etiqueta: região do Brasil ou internacional
            string tag = r >= 0 ? RegionNames[r].ToUpper() : "INTERNACIONAL";
            float tagW = 190 * u;
            Rect tr = new Rect(card.xMax - tagW - 16 * u, card.y + (cardH - 36 * u) / 2f, tagW, 36 * u);
            Panel(tr, new Color(accent.r * 0.5f, accent.g * 0.5f, accent.b * 0.5f, 0.95f));
            Shadowed(tr, tag, Style(16, FontStyle.Bold, TextAnchor.MiddleCenter, u), Color.white);

            float tw = tr.x - tx - 12 * u;
            Shadowed(new Rect(tx, card.y + 10 * u, tw, 42 * u), metas[i].name, Style(28, FontStyle.Bold, TextAnchor.MiddleLeft, u), Color.white);
            Shadowed(new Rect(tx, card.y + 50 * u, tw, 32 * u), metas[i].artist, Style(20, FontStyle.Normal, TextAnchor.MiddleLeft, u), new Color(1f, 0.85f, 0.4f));
            if (GUI.Button(card, GUIContent.none, GUIStyle.none))
            {
                if (sel) StartSelected();
                else { menuCursor = i; FixDifficulty(1); PlayPreview(); ListScenery(); }
            }
        }
        // setinhas indicando que tem mais músicas pra cima/baixo
        var arrow = Style(26, FontStyle.Bold, TextAnchor.MiddleCenter, u);
        if (listTop > 0) Shadowed(new Rect(x0, y0 - 34 * u, cardW, 30 * u), "↑", arrow, new Color(1f, 1f, 1f, 0.7f));
        if (listTop + visible < n) Shadowed(new Rect(x0, listBottom - 4 * u, cardW, 30 * u), "↓", arrow, new Color(1f, 1f, 1f, 0.7f));

        float pw = 620 * u, ph = Mathf.Min(800 * u, Screen.height - 240 * u);
        Rect side = new Rect(Screen.width - 80 * u - pw, 160 * u, pw, ph);
        Panel(side, new Color(0.05f, 0.05f, 0.09f, 0.9f));
        if (menuCursor >= 0 && menuCursor < n) DrawSongPanel(menuCursor, new Rect(side.x, side.y + 20 * u, pw, ph - 30 * u), u);

        Shadowed(new Rect(80 * u, Screen.height - 50 * u, Screen.width, 40 * u),
                 "↑ ↓ escolher  •  ← → dificuldade  •  ENTER jogar  •  ESC voltar",
                 Style(20, FontStyle.Normal, TextAnchor.MiddleLeft, u), new Color(0.8f, 0.8f, 0.85f));
    }

    // =================================================================
    //  MODO CARREIRA: a história da banda pelo Brasil
    //  Cada show tem uma música, um lugar, uma meta e diálogos
    //  antes (pre) e depois (post). Progresso salvo no PlayerPrefs.
    // =================================================================
    const int GoalStars = 0, GoalStreak = 1, GoalAccuracy = 2, GoalRival = 3, GoalNoRed = 4, GoalPhrases = 5;

    class CareerShow
    {
        public string chapter, title, region, folder, venue, city;
        public int goal;
        public float value;
        public Vector2 lonLat;
        public string[] pre, post, choiceB;
    }

    static CareerShow Show(string chapter, string title, string region, string folder, string venue, string city, float lon, float lat,
                           int goal, float value, string[] pre, string[] post, string[] choiceB = null)
        => new CareerShow { chapter = chapter, title = title, region = region, folder = folder, venue = venue, city = city, lonLat = new Vector2(lon, lat),
                            goal = goal, value = value, pre = pre, post = post, choiceB = choiceB };

    // falas: "Nome|texto"  •  narrador: "|texto"  •  escolha: "?|opção A|opção B"
    static readonly CareerShow[] Career =
    {
        // ======================= PRÓLOGO =======================
        Show("PRÓLOGO", "A Garagem", "nordeste", "OsMelhores", "Barraca na Praia de Iracema", "Fortaleza", -38.54f, -3.72f, GoalStars, 3,
            new[] {
                "|Fortaleza, sábado, onze da noite. Numa garagem do Benfica, uma banda sem nome ensaia pela quinta vez a mesma música.",
                "Tonhão|Boa noite, Festival Rock in Brazil! Obrigado, cem mil pessoas!",
                "Kadu|Tonhão, é o cachorro da vizinha. E ele tá latindo pra você, não pra gente.",
                "Lia|Gente. GENTE. Olhem o celular. O vídeo do ensaio que eu postei ontem passou de cem mil visualizações.",
                "Kadu|Cem mil? Deve ser robô.",
                "Lia|Robô não marca show, Kadu. O dono de uma barraca na Praia de Iracema quer a gente tocando lá. Hoje.",
                "Tonhão|Hoje?! A Jurema tá sem gasolina, com um farol queimado e um pneu careca.",
                "Você|A Jurema já levou a gente pra lugar pior. Pega os cabos. A gente vai." },
            new[] {
                "|Ninguém sabia o nome da banda. Mas, no fim do show, a calçada da Beira-Mar estava lotada.",
                "Tonhão|Um cara me deu um espetinho de graça. Um ESPETINHO, gente. A gente é famoso.",
                "Lia|E a noite não acabou: tem uma festa no Dragão do Mar, e o palco é nosso." }),

        Show("PRÓLOGO", "A Garagem", "nordeste", "Matue04AM", "Festa no Dragão do Mar", "Fortaleza", -38.54f, -3.72f, GoalStreak, 25,
            new[] {
                "|Duas da manhã. A fila pra entrar na festa dobra a esquina.",
                "Kadu|Gente, eu tenho prova de cálculo na segunda.",
                "Tonhão|E eu tenho uma van sem farol. Todo mundo tem problema, Kadu.",
                "Lia|Tem gente nessa fila que veio só porque viu o vídeo da praia.",
                "Você|Então ninguém dorme hoje. Bora até o sol nascer." },
            new[] {
                "|Quatro da manhã. O céu de Fortaleza começa a clarear e ninguém quer ir pra casa.",
                "Lia|Chegou um convite: um produtor de São João viu o vídeo. Querem a gente num arraiá no interior de Pernambuco.",
                "Kadu|Pernambuco? Isso é... longe. Tipo, estrada de verdade.",
                "Você|Então é isso. Começou a turnê." }),

        // ======================= CAPÍTULO 1 =======================
        Show("CAPÍTULO 1", "Raízes", "nordeste", "AsaBranca", "Arraiá no sertão", "Caruaru", -35.97f, -8.28f, GoalStreak, 30,
            new[] {
                "|Sete horas de estrada depois, a Jurema chega ao sertão. Fogueira acesa, bandeirinhas e um palco de tábua.",
                "Seu Zé|Então é essa a banda de rock da capital. Cabelo grande, roupa preta e cara de quem nunca viu uma sanfona.",
                "Kadu|A gente já viu sanfona. Na televisão.",
                "Seu Zé|Hum. Escuta, menino: rock sem raiz é árvore sem chão. Cai no primeiro vento.",
                "Lia|E o que o senhor sugere?",
                "Seu Zé|Toquem o hino daqui. Do jeito de vocês, com guitarra e tudo. Mas sem parar no meio, que esse povo dança até o sol nascer.",
                "Tonhão|Asa Branca com bateria de rock... Seu Zé, o senhor é um gênio.",
                "Seu Zé|Sou não. Gênio foi o Gonzagão. Eu só tenho boa memória." },
            new[] {
                "Seu Zé|Eita! Fazia anos que eu não via esse terreiro tão cheio. Agora sim: tem raiz.",
                "Seu Zé|Toma esse chapéu de couro, menino. Era do meu pai. Vocês vão precisar dele mais do que eu.",
                "Você|Seu Zé... eu não posso aceitar.",
                "Seu Zé|Pode e vai. E manda um abraço pra Bahia. Lá eles vão querer ver se vocês aguentam o tranco." }),

        Show("CAPÍTULO 1", "Raízes", "nordeste", "TetoDeVidro", "Pelourinho", "Salvador", -38.50f, -12.97f, GoalAccuracy, 75,
            new[] {
                "|Salvador, Bahia. As ladeiras do Pelourinho estão cheias, e o povo espera axé.",
                "Kadu|Eles querem axé. A gente chega com distorção. Isso vai dar errado.",
                "Lia|Kadu, a Bahia também é rock. Tem gente daqui que saiu do underground e lotou o Brasil inteiro.",
                "Tonhão|Fora que eu tô de chapéu de couro. Ninguém vaia um baterista de chapéu de couro.",
                "Você|Só não dá pra errar. Aqui o público sabe a música de cor." },
            new[] {
                "|O Pelourinho veio abaixo. Mas, encostado num casarão, um homem de terno anotava tudo num caderninho.",
                "Lia|Vocês viram aquele cara de terno? Num calor de 35 graus?",
                "Tonhão|Deve ser fiscal da prefeitura. Vamos embora antes que ele cobre alguma coisa.",
                "Lia|Engraçado... acabou de chegar um convite: tocar numa festa de aparelhagem em Belém." }),

        // ======================= CAPÍTULO 2 =======================
        Show("CAPÍTULO 2", "O Temporal", "norte", "Temporal", "Festa de aparelhagem", "Belém", -48.50f, -1.45f, GoalPhrases, 2,
            new[] {
                "|Estrada para Belém. O céu fica preto em cinco minutos.",
                "Tonhão|Não, não, não... Jurema, você não faz isso comigo. Hoje não!",
                "|A van tosse, engasga e para no acostamento, debaixo do maior temporal do ano.",
                "Kadu|Pronto. A turnê acabou. Vou morar aqui e plantar açaí.",
                "DJ Rayane|Ei! Banda parada na chuva? Que cena triste. Sobe aqui no caminhão!",
                "DJ Rayane|Eu levo vocês e reboco a van. Em troca, vocês tocam hoje na minha aparelhagem.",
                "Lia|Aquela festa com a nave cheia de luz?",
                "DJ Rayane|Essa mesma. E a regra é uma só: a nave só acende de verdade quando a banda manda ver no Poder Estelar." },
            new[] {
                "DJ Rayane|Vocês são malucos! A nave nunca brilhou tanto. Até o meu tio dançou, e ele não dança desde 1998.",
                "DJ Rayane|Meu primo deu um jeito na Jurema. E tem mais: vai rolar um festival de rock em Manaus. Já falei de vocês pra organização.",
                "Kadu|Manaus? Mais estrada?",
                "Tonhão|A Jurema nasceu pra isso, Kadu." }),

        Show("CAPÍTULO 2", "O Temporal", "norte", "GoingUnder", "Festival de rock na floresta", "Manaus", -60.02f, -3.12f, GoalStars, 3,
            new[] {
                "|Manaus, Amazonas. Um festival de rock no meio da floresta, com som de primeira e calor de quarenta graus.",
                "Lia|Aqui o público pede música gringa. A gente vai ter que tocar uma de fora.",
                "Kadu|Eu sei tocar essa! Treinei no quarto a adolescência inteira.",
                "Tonhão|O Kadu animado com alguma coisa. Alguém anota a data." },
            new[] {
                "|O público de Manaus cantou cada palavra. Na saída, um panfleto estava preso no para-brisa da Jurema.",
                "Lia|\"Batalha de Bandas de Brasília. Inscrições abertas. Prêmio: abrir um festival.\"",
                "Você|Brasília... a capital do rock.",
                "Kadu|A capital do rock e das bandas que vão humilhar a gente." }),

        // ======================= CAPÍTULO 3 =======================
        Show("CAPÍTULO 3", "A Capital do Rock", "centro_oeste", "QuePaisEEsse", "Batalha de Bandas", "Brasília", -47.88f, -15.79f, GoalRival, 2.1f,
            new[] {
                "|Brasília. A cidade de onde saíram algumas das maiores bandas do rock nacional.",
                "Bruno Plug|Olha só, a bandinha da van! Vieram tocar ou fazer turismo no Eixo Monumental?",
                "Lia|E você é...?",
                "Bruno Plug|Bruno, vocalista d'Os Plugados. Contrato com gravadora, clipe na TV, patrocínio de energético. Já ouviram falar, né?",
                "Kadu|(cochichando) Eu já ouvi. Eles são bons, gente. Muito bons.",
                "Tonhão|Kadu, a gente encarou sertão, Pelourinho e temporal. Não vai ser um topete rosa que vai assustar a gente.",
                "Bruno Plug|Vamos ver no placar, baterista." },
            new[] {
                "|O placar não mente: a bandinha da van venceu a batalha.",
                "Bruno Plug|Sorte de principiante. Isso não vai se repetir.",
                "Vicente|Calma, Bruno. Esses quatro têm algo... interessante. Vicente Valença, da Valença Discos.",
                "Vicente|Fiquem com o meu cartão. Quando cansarem de empurrar essa van, me liguem.",
                "Lia|O cara de terno do Pelourinho. Ele tá seguindo a gente desde a Bahia." }),

        Show("CAPÍTULO 3", "A Capital do Rock", "centro_oeste", "RUMine", "Noite de rock num bar", "Goiânia", -49.25f, -16.68f, GoalStreak, 40,
            new[] {
                "|Goiânia. O prêmio da batalha incluía uma noite inteira num bar de rock da cidade.",
                "Tonhão|Lia, você tá olhando esse cartão do Vicente faz meia hora.",
                "Lia|Ele apareceu na Bahia e em Brasília. Ninguém segue uma banda pelo país à toa.",
                "Kadu|Talvez ele só goste da gente?",
                "Lia|Gente como o Vicente não gosta de banda. Gosta de lucro.",
                "Você|Hoje a gente não pensa nisso. Hoje é rock." },
            new[] {
                "|O bar bateu o recorde de público. Mas, na manhã seguinte, o contratante do Sul ligou com uma notícia ruim.",
                "Lia|Cancelaram o festival de Porto Alegre. Sobrou um barzinho pequeno, numa noite fria de chuva.",
                "Kadu|Que ótimo. Frio, chuva e ninguém pra ver." }),

        // ======================= CAPÍTULO 4 =======================
        Show("CAPÍTULO 4", "A Crise", "sul", "MyImmortal", "Bar vazio numa noite de chuva", "Porto Alegre", -51.23f, -30.03f, GoalAccuracy, 70,
            new[] {
                "|Porto Alegre. Seis graus, chuva fina e um bar com doze pessoas.",
                "Kadu|Doze. Eu contei. Doze pessoas e um cachorro.",
                "Tonhão|O cachorro já é fã. Olha ele balançando o rabo.",
                "Lia|Vamos fazer diferente hoje. Uma música calma, só voz, piano e guitarra limpa.",
                "Kadu|Pra quê? Ninguém liga.",
                "Lia|Eu ligo, Kadu." },
            new[] {
                "|No fim da música, as doze pessoas estavam de pé. Uma delas chorava.",
                "Kadu|...Foi bonito. Mas eu tô cansado, gente. Cansado de verdade.",
                "Kadu|Amanhã tem esse rodeio no Paraná. Depois disso, acho que eu volto pra Fortaleza.",
                "Você|Kadu...",
                "Lia|Deixa ele dormir. Amanhã a gente conversa." }),

        Show("CAPÍTULO 4", "A Crise", "sul", "Evidencias", "Rodeio no interior", "Paraná", -51.16f, -23.31f, GoalNoRed, 0.34f,
            new[] {
                "|Interior do Paraná. O contratante mudou o show na última hora: agora a banda vai tocar num rodeio.",
                "Locutor|E agora, direto do Nordeste... uma banda de... roque? Segura, peão!",
                "Kadu|Ninguém aqui gosta de rock. Olha a cara deles.",
                "Kadu|É isso. Esse é o meu último show. Meu pai tinha razão, eu devia estar estudando pra concurso.",
                "Lia|Kadu. Olha pra mim. Lembra do Seu Zé? A gente não toca o que eles odeiam. A gente toca o que eles amam, do nosso jeito.",
                "Tonhão|Uma sertaneja com distorção. O rodeio inteiro vai cantar junto. Confia em mim.",
                "Kadu|...Tá. Mas se der errado, eu volto pra Fortaleza de ônibus." },
            new[] {
                "|No refrão, o rodeio inteiro cantou junto. Até o locutor chorou no microfone.",
                "Kadu|Eles cantaram com a gente. Eles CANTARAM com a gente!",
                "Kadu|Esquece o concurso. Eu tô dentro até o fim.",
                "Tonhão|Esse é o meu baixista! Próxima parada: Rio de Janeiro!" }),

        // ======================= CAPÍTULO 5 =======================
        Show("CAPÍTULO 5", "A Proposta", "sudeste", "Brasileirinho", "Roda de choro na Lapa", "Rio de Janeiro", -43.20f, -22.90f, GoalAccuracy, 80,
            new[] {
                "|Rio de Janeiro. Na porta do hotel, um carro preto espera a banda.",
                "Vicente|Vocês chegaram longe. Mas longe não é o topo. Eu posso colocar vocês no palco principal do Festival Rock in Brazil.",
                "Vicente|Contrato de cinco discos, turnê, clipe. Só uns ajustes: nome novo, roupa nova, som novo. Chega dessa história de sanfona e de regional.",
                "Lia|Ou seja... deixar de ser a gente.",
                "Vicente|Ou seja, ficar famoso. Decidam agora. Eu não faço proposta duas vezes.",
                "?|Recusar a proposta|Aceitar a proposta",
                "Você|Valeu, Vicente. Mas a gente chega no festival do nosso jeito.",
                "Vicente|Então cheguem sozinhos. Sem gravadora, ninguém lota show em São Paulo.",
                "Tonhão|Desafio aceito, engravatado.",
                "Lia|Primeiro passo: uma roda de choro na Lapa. Os mestres do choro não perdoam nota errada." },
            new[] {
                "|Na Lapa, os mestres do choro aplaudiram de pé. Um deles pediu a palheta do guitarrista de lembrança.",
                "DJ Rayane|EI! A minha banda de rock favorita, no Rio?!",
                "DJ Rayane|Tô aqui produzindo uma sequência com uns MCs. Hoje tem baile de paredão, e vocês vão tocar comigo!" },
            new[] {
                "Você|...Fechado. A gente aceita.",
                "|Seis meses depois, a banda se chama \"Plugados 2\". Mesma roupa, mesmo som, nenhuma raiz.",
                "|Os shows lotam, mas ninguém canta junto. Kadu sai da banda na segunda semana. A Jurema vai pro ferro-velho.",
                "|FIM ALTERNATIVO. Mas toda boa história merece uma segunda chance... volte e escolha de novo." }),

        Show("CAPÍTULO 5", "A Proposta", "sudeste", "SequenciaFeiticeira", "Baile do paredão", "Rio de Janeiro", -43.20f, -22.90f, GoalPhrases, 3,
            new[] {
                "|Um baile com um paredão de som do tamanho de um prédio. A DJ Rayane comanda tudo lá de cima.",
                "DJ Rayane|Funk e rock no mesmo palco! A sequência de hoje é feitiço puro.",
                "Tonhão|Eu nunca toquei funk na vida.",
                "DJ Rayane|Tonhão, é só bater forte e sorrir. Você já faz isso o dia inteiro.",
                "Lia|E as luzes do paredão?",
                "DJ Rayane|Mesma regra de Belém: Poder Estelar acende tudo." },
            new[] {
                "DJ Rayane|O baile tremeu! Essa sequência com vocês vai virar faixa bônus.",
                "DJ Rayane|E ó: um amigo meu faz um baile no alto do morro amanhã. Lá o público é exigente." }),

        Show("CAPÍTULO 5", "A Proposta", "sudeste", "EsperaEuChegar", "Baile no morro", "Rio de Janeiro", -43.20f, -22.90f, GoalStreak, 50,
            new[] {
                "|Um baile no alto do morro. Os paredões de som são tão fortes que dá pra sentir o grave no peito.",
                "Lia|Aqui ninguém sabe quem a gente é. Se a gente parar, o baile esfria.",
                "Tonhão|Então ninguém para. Kadu, segura esse grave como se fosse a última coisa da sua vida.",
                "Kadu|Sem pressão, né?" },
            new[] {
                "Tonhão|Viralizou de novo! Um milhão de visualizações numa noite!",
                "Kadu|E o show de São Paulo... esgotou?! ESGOTOU?!",
                "Você|São Paulo, lá vamos nós." }),

        Show("CAPÍTULO 5", "A Proposta", "sudeste", "Brasil", "Casa de shows lotada", "São Paulo", -46.63f, -23.55f, GoalStars, 4,
            new[] {
                "|São Paulo. Oito mil ingressos. Vicente apostou que não iam vender nem a metade.",
                "Kadu|Esgotado. Sem gravadora, sem clipe, sem patrocínio de energético.",
                "Lia|Só com uma van velha, um chapéu de couro e um monte de gente que cantou com a gente pelo caminho.",
                "Tonhão|E um baterista lindo. Não esquece do baterista lindo." },
            new[] {
                "|Na saída do show, um envelope com o selo do festival estava preso no para-brisa da Jurema.",
                "Lia|\"Convite oficial: Festival Rock in Brazil. Abertura do palco principal.\"",
                "Tonhão|(chorando) Jurema... a gente conseguiu, minha filha." }),

        // ======================= CAPÍTULO 6 =======================
        Show("CAPÍTULO 6", "A Sabotagem", "sudeste", "EverybodysFool", "Bar no centro da cidade", "Belo Horizonte", -43.94f, -19.92f, GoalAccuracy, 75,
            new[] {
                "|Belo Horizonte. Faltam duas semanas pro festival. Na manhã do show, a porta da Jurema amanhece arrombada.",
                "Tonhão|Levaram TUDO. Bateria, baixo, as guitarras... até o meu banquinho!",
                "Kadu|Quem rouba um banquinho?",
                "Lia|Alguém que quer a gente fora do festival. Um carro preto passou aqui de madrugada.",
                "Você|Vicente.",
                "|Uma banda da cidade empresta os instrumentos. Ninguém conhece o equipamento, mas o show precisa acontecer." },
            new[] {
                "|Com instrumento emprestado e tudo, o bar veio abaixo.",
                "Kadu|Gente, olhem isso. Tão espalhando na internet que a gente cancelou o festival.",
                "Lia|Mentira. A gente precisa mostrar que tá vivo. Tem um show na praia de Vitória amanhã." }),

        Show("CAPÍTULO 6", "A Sabotagem", "sudeste", "DontStay", "Show na praia", "Vitória", -40.31f, -20.32f, GoalPhrases, 2,
            new[] {
                "|Vitória, Espírito Santo. Palco montado na areia e mais de cinco mil pessoas.",
                "|No meio da primeira música, as luzes do palco apagam. Alguém cortou o cabo de energia.",
                "Tonhão|Só sobrou o gerador de emergência!",
                "Lia|Então a gente acende esse palco na marra. Poder Estelar, galera!" },
            new[] {
                "|As lanternas dos celulares viraram um mar de luz. Ninguém foi embora.",
                "Kadu|Gente... o Bruno tá chamando a gente pra um duelo ao vivo numa rádio de São Paulo.",
                "Tonhão|O topete rosa de novo?" }),

        Show("CAPÍTULO 6", "A Sabotagem", "sudeste", "GivenUp", "Duelo ao vivo na rádio", "São Paulo", -46.63f, -23.55f, GoalRival, 2.2f,
            new[] {
                "|São Paulo. Estúdio de rádio, ao vivo para o Brasil inteiro. De um lado, Os Plugados. Do outro, a banda da van.",
                "Bruno Plug|Ouvi dizer que roubaram os instrumentos de vocês. Que pena, hein?",
                "Lia|Engraçado você saber disso. Não saiu em lugar nenhum.",
                "Bruno Plug|...Toca logo, vai." },
            new[] {
                "|Os ouvintes votaram. A banda da van venceu o duelo.",
                "Bruno Plug|(baixinho) Ei. Eu não sabia do roubo, tá? Foi o Vicente.",
                "Bruno Plug|Ele fica com quase todo o nosso dinheiro também. Pra ele, a gente é só produto.",
                "Lia|Então por que você não sai?",
                "Bruno Plug|Contrato. Mas no festival... a gente se vê no palco. Do jeito certo." }),

        // ======================= FINAL =======================
        Show("FINAL", "Festival Rock in Brazil", "livre", "TheKill", "Festival Rock in Brazil – música 1", "Rio de Janeiro", -43.20f, -22.90f, GoalStars, 3,
            new[] {
                "|O grande dia. Cem mil pessoas, telões gigantes e a Jurema estacionada atrás do palco.",
                "Vicente|Bela história. Mas quem fecha a noite são Os Plugados. Vocês são só a abertura.",
                "Bruno Plug|Nada de truque hoje, Vicente. Que vença a melhor banda.",
                "Você|Então a gente vai tocar como se fosse o último show da vida.",
                "Lia|Cinco músicas. Uma de cada vez. Bora." },
            new[] { "Lia|Eles estão cantando junto! Próxima!" }),

        Show("FINAL", "Festival Rock in Brazil", "livre", "Faint", "Festival Rock in Brazil – música 2", "Rio de Janeiro", -43.20f, -22.90f, GoalPhrases, 2,
            new[] { "|Segunda música. Os telões do festival só ficam azuis com Poder Estelar.", "Tonhão|Hora de acender esse lugar." },
            new[] { "Tonhão|Os telões explodiram! Olha esse mar de gente!" }),

        Show("FINAL", "Festival Rock in Brazil", "livre", "PointsOfAuthority", "Festival Rock in Brazil – música 3", "Rio de Janeiro", -43.20f, -22.90f, GoalAccuracy, 80,
            new[] { "|Terceira música. A plateia já pula junto com a banda.", "Kadu|Minhas mãos tão tremendo. Mas é de felicidade." },
            new[] { "Kadu|Mais duas. Só mais duas." }),

        Show("FINAL", "Festival Rock in Brazil", "livre", "AfterLife", "Festival Rock in Brazil – música 4", "Rio de Janeiro", -43.20f, -22.90f, GoalStreak, 60,
            new[] { "|Quarta música. O sol se põe atrás do palco e cem mil celulares se acendem.", "Lia|Essa é pra todo mundo que ajudou a gente a chegar até aqui." },
            new[] { "Tonhão|Agora só falta o duelo." }),

        Show("FINAL", "Festival Rock in Brazil", "livre", "EmptinessMachine", "Festival Rock in Brazil – o duelo", "Rio de Janeiro", -43.20f, -22.90f, GoalRival, 2.5f,
            new[] {
                "|O festival transformou o encerramento num duelo. Os Plugados tocaram primeiro, e o placar está no telão.",
                "Bruno Plug|Superem isso, se conseguirem!",
                "Kadu|Pela Jurema.",
                "Tonhão|Pelo Seu Zé.",
                "Lia|Por todo mundo que cantou com a gente nessa estrada." },
            new[] {
                "|O placar do telão vira. A plateia grita o nome da banda até o chão tremer.",
                "Bruno Plug|Vocês mereceram. De verdade.",
                "|Atrás do palco, dois policiais esperam Vicente perto do carro preto. Os instrumentos roubados estavam no porta-malas.",
                "Seu Zé|(na grade, de chapéu de couro) Eu não disse? Rock com raiz para em pé.",
                "Lia|E agora?",
                "Você|Agora? Agora a gente pega a estrada de novo.",
                "|FIM. Obrigado por jogar o Modo Carreira de Rock in Brazil!" }),
    };

    // ---------- estado (estático = sobrevive ao recarregar a cena) ----------
    static bool careerMode;
    static int careerSel;
    static int careerDlgShow = -1, careerDlgKind;    // kind: 0 antes do show, 1 depois, 2 final alternativo
    static bool careerPlayAfter;                      // depois da conversa já começa o show
    string[] dlgLines;
    int dlgLine;
    float dlgStart;
    bool dlgChoosing;
    int dlgChoice;
    float minRock = 1f;
    bool careerEvaluated, careerGoalMet, careerFirstClear;
    int careerFansGained, careerRivalScore;
    readonly Dictionary<string, Texture2D> portraitCache = new Dictionary<string, Texture2D>();

    int SongByFolder(string f)
    {
        for (int i = 0; i < songs.Count; i++) if (songs[i].folder == f) return i;
        return -1;
    }

    bool CareerAvailable => mapLoaded && SongByFolder(Career[0].folder) >= 0;

    // próximo show liberado (pula shows cuja música não está na pasta)
    const int CareerVersion = 2;
    static void MigrateCareer()
    {
        if (PlayerPrefs.GetInt("car_ver", 1) == CareerVersion) return;
        for (int k = 0; k < 60; k++) { PlayerPrefs.DeleteKey("car_st_" + k); PlayerPrefs.DeleteKey("car_fa_" + k); PlayerPrefs.DeleteKey("car_pre_" + k); }
        PlayerPrefs.DeleteKey("car_prog");
        PlayerPrefs.SetInt("car_ver", CareerVersion);
        PlayerPrefs.Save();
    }

    int CareerProg()
    {
        MigrateCareer();
        int p = Mathf.Clamp(PlayerPrefs.GetInt("car_prog", 0), 0, Career.Length);
        while (p < Career.Length && SongByFolder(Career[p].folder) < 0) p++;
        return p;
    }
    static int CareerStars(int k) => PlayerPrefs.GetInt("car_st_" + k, 0);
    static bool CareerPreSeen(int k) => PlayerPrefs.GetInt("car_pre_" + k, 0) == 1;
    static int CareerFans()
    {
        int s = 0;
        for (int k = 0; k < Career.Length; k++) s += PlayerPrefs.GetInt("car_fa_" + k, 0);
        return s;
    }
    string GoalText(CareerShow s)
    {
        switch (s.goal)
        {
            case GoalStars: return $"Faça {s.value:0} estrelas ou mais";
            case GoalStreak: return $"Faça uma sequência de {s.value:0} notas";
            case GoalAccuracy: return $"Acerte {s.value:0}% das notas";
            case GoalRival: return "Faça mais pontos que Os Plugados";
            case GoalNoRed: return "Não deixe o medidor de rock ficar no vermelho";
            default: return $"Complete {s.value:0} frases de Poder Estelar";
        }
    }

    int RivalScore(CareerShow s) => Mathf.RoundToInt(notesTotal * notePoints * s.value / 100f) * 100;

    bool CareerGoalMet(CareerShow s)
    {
        if (failed) return false;
        float pct = notesTotal > 0 ? notesHit * 100f / notesTotal : 0f;
        switch (s.goal)
        {
            case GoalStars: return ResultStars() >= s.value;
            case GoalStreak: return bestStreak >= s.value;
            case GoalAccuracy: return pct >= s.value - 0.001f;
            case GoalRival: return score > RivalScore(s);
            case GoalNoRed: return minRock >= s.value;
            default: return phrasesDone >= s.value;
        }
    }

    // chamado no fim da música (Finish)
    void EvaluateCareer()
    {
        careerEvaluated = false;
        if (!careerMode || careerSel < 0 || careerSel >= Career.Length || recordMode) return;
        CareerShow s = Career[careerSel];
        careerEvaluated = true;
        careerRivalScore = RivalScore(s);
        careerGoalMet = CareerGoalMet(s);
        float dm = difficulty == Difficulty.Easy ? 0.6f : difficulty == Difficulty.Medium ? 1f : difficulty == Difficulty.Hard ? 1.4f : 1.8f;
        int fans = failed ? 0 : Mathf.RoundToInt((ResultStars() * 1500 + (careerGoalMet ? 2500 : 0)) * dm);
        int oldFans = PlayerPrefs.GetInt("car_fa_" + careerSel, 0);
        careerFansGained = Mathf.Max(0, fans - oldFans);
        if (fans > oldFans) PlayerPrefs.SetInt("car_fa_" + careerSel, fans);
        if (careerGoalMet && ResultStars() > CareerStars(careerSel)) PlayerPrefs.SetInt("car_st_" + careerSel, ResultStars());
        careerFirstClear = careerGoalMet && careerSel == CareerProg();
        if (careerFirstClear)
        {
            PlayerPrefs.SetInt("car_prog", careerSel + 1);
            if (s.post != null && s.post.Length > 0) { careerDlgShow = careerSel; careerDlgKind = 1; careerPlayAfter = false; }
        }
        PlayerPrefs.Save();
    }

    // botão CONTINUAR do resultado no modo carreira
    void CareerContinue()
    {
        if (careerFirstClear && careerDlgShow < 0) careerSel = Mathf.Min(CareerProg(), Career.Length - 1);
        BackToMenu();
    }

    // apagar o progresso (pede pra clicar duas vezes)
    float resetConfirmUntil;
    void ResetCareer()
    {
        if (Time.time > resetConfirmUntil) { resetConfirmUntil = Time.time + 3f; return; }
        resetConfirmUntil = 0f;
        for (int k = 0; k < Career.Length; k++)
        {
            PlayerPrefs.DeleteKey("car_st_" + k); PlayerPrefs.DeleteKey("car_fa_" + k); PlayerPrefs.DeleteKey("car_pre_" + k);
        }
        PlayerPrefs.DeleteKey("car_prog");
        PlayerPrefs.Save();
        careerSel = 0; careerDlgShow = -1;
        FixDifficulty(1); PlayPreview(); CareerScenery();
    }

    void StartCareerShow(int k)
    {
        int si = SongByFolder(Career[k].folder);
        if (si < 0) return;
        careerMode = true;
        careerSel = k;
        selectedSong = si;
        goToMap = true;
        fromFreeMode = false;
        ReloadScene();
    }

    // ENTER no show escolhido: conversa antes (primeira vez) ou já toca
    void CareerPlay(int k)
    {
        if (k > CareerProg()) return;
        CareerShow s = Career[k];
        if (!CareerPreSeen(k) && s.pre != null && s.pre.Length > 0) { OpenDialogue(k, 0, true); return; }
        StartCareerShow(k);
    }

    void OpenDialogue(int show, int kind, bool playAfter)
    {
        careerDlgShow = show; careerDlgKind = kind; careerPlayAfter = playAfter; careerSel = show;
        Transition(() => { GoToPageNow(MenuPage.Dialogue); SetupDialogue(); });
    }

    void SetupDialogue()
    {
        if (careerDlgShow < 0) { dlgLines = new string[0]; return; }
        CareerShow s = Career[careerDlgShow];
        dlgLines = careerDlgKind == 0 ? s.pre : careerDlgKind == 1 ? s.post : s.choiceB;
        if (dlgLines == null) dlgLines = new string[0];
        dlgLine = 0; dlgChoosing = false; dlgChoice = 0; dlgGoalCard = false; dlgLastBlip = 0;
        bool chapterStart = careerDlgShow == 0 || Career[careerDlgShow - 1].chapter != s.chapter;
        dlgTitleUntil = careerDlgKind == 0 && chapterStart ? Time.time + 2.8f : 0f;
        dlgStart = Mathf.Max(Time.time, dlgTitleUntil);
        PrepareCast();
        CheckChoice();
    }

    void CheckChoice()
    {
        dlgChoosing = dlgLine < dlgLines.Length && dlgLines[dlgLine].StartsWith("?");
        dlgChoice = 0;
    }

    int DlgChars => Mathf.FloorToInt((Time.time - dlgStart) * 55f);

    void DialogueAdvance()
    {
        if (dlgGoalCard) return;
        if (Time.time < dlgTitleUntil) { dlgTitleUntil = 0f; dlgStart = Time.time; return; }
        if (dlgLine >= dlgLines.Length) { FinishDialogue(); return; }
        string text = LineText(dlgLines[dlgLine]);
        if (!dlgChoosing && DlgChars < text.Length) { dlgStart = -1000f; return; }   // completa o texto
        if (dlgChoosing)
        {
            if (dlgChoice == 1 && Career[careerDlgShow].choiceB != null)
            {
                careerDlgKind = 2;
                dlgLines = Career[careerDlgShow].choiceB;
                dlgLine = 0; dlgStart = Time.time; dlgChoosing = false; dlgLastBlip = 0;
                PrepareCast();
                return;
            }
            dlgChoosing = false;
        }
        dlgLine++;
        dlgStart = Time.time; dlgLastBlip = 0;
        if (dlgLine >= dlgLines.Length) FinishDialogue();
        else CheckChoice();
    }

    void FinishDialogue()
    {
        int show = careerDlgShow, kind = careerDlgKind;
        careerDlgShow = -1;
        if (show < 0) { GoToPage(MenuPage.Career); return; }
        if (kind == 0)
        {
            PlayerPrefs.SetInt("car_pre_" + show, 1); PlayerPrefs.Save();
            if (careerPlayAfter) { careerSel = show; dlgGoalCard = true; return; }   // mostra a meta e espera o ENTER
        }
        if (kind == 1 && show == Career.Length - 1) { creditsScroll = 0f; careerMode = false; GoToPage(MenuPage.Credits); return; }   // fim da história: créditos
        if (kind == 1) careerSel = Mathf.Min(CareerProg(), Career.Length - 1);
        GoToPage(MenuPage.Career);
    }

    static string LineSpeaker(string l) { int i = l.IndexOf('|'); return i < 0 ? "" : l.Substring(0, i); }
    static string LineText(string l) { int i = l.IndexOf('|'); return i < 0 ? l : l.Substring(i + 1); }

    void CareerScenery()
    {
        if (careerSel < 0 || careerSel >= Career.Length) return;
        int si = SongByFolder(Career[careerSel].folder);
        SetScenery(Career[careerSel].region, si >= 0 ? songs[si].scenery : null);
    }

    void CareerMove(int dir)
    {
        int max = Mathf.Min(CareerProg(), Career.Length - 1);
        careerSel = Mathf.Clamp(careerSel + dir, 0, max);
        FixDifficulty(1); PlayPreview(); CareerScenery();
    }

    void UpdateCareerPage(bool enter)
    {
        if (Pressed(kDown) || GpDown()) CareerMove(1);
        if (Pressed(kUp) || GpUp()) CareerMove(-1);
        if (Pressed(kRight) || GpRight()) { selectedDifficulty = (Difficulty)(((int)selectedDifficulty + 1) % 4); FixDifficulty(1); }
        if (Pressed(kLeft) || GpLeft()) { selectedDifficulty = (Difficulty)(((int)selectedDifficulty + 3) % 4); FixDifficulty(-1); }
        if (enter) CareerPlay(careerSel);
        if (Pressed(kTab) && CareerPreSeen(careerSel)) OpenDialogue(careerSel, 0, false);   // rever a história
        if (Pressed(kEsc) || GpBack()) { careerMode = false; GoToPage(MenuPage.Mode); }
    }

    void UpdateDialoguePage(bool enter)
    {
        if (dlgLines == null) SetupDialogue();
        if (dlgGoalCard)
        {
            if (enter || Pressed(KeySpace())) { dlgGoalCard = false; StartCareerShow(careerSel); }
            else if (Pressed(kEsc) || GpBack()) { dlgGoalCard = false; GoToPage(MenuPage.Career); }
            return;
        }
        if (Time.time < dlgTitleUntil)
        {
            if (enter || Pressed(KeySpace()) || Pressed(kEsc)) { dlgTitleUntil = 0f; dlgStart = Time.time; }
            return;
        }
        UpdateDialogueBlips();
        if (dlgChoosing && (Pressed(kUp) || Pressed(kDown) || Pressed(kLeft) || Pressed(kRight) || GpUp() || GpDown() || GpLeft() || GpRight())) dlgChoice = 1 - dlgChoice;
        if (enter || Pressed(KeySpace())) DialogueAdvance();
        if (Pressed(kEsc) || GpBack())
        {
            // pula a conversa (menos a escolha da proposta, que precisa de resposta)
            for (int guard = 0; guard < 100 && dlgLine < dlgLines.Length && !dlgLines[dlgLine].StartsWith("?"); guard++) dlgLine++;
            dlgStart = -1000f;
            if (dlgLine >= dlgLines.Length) FinishDialogue(); else CheckChoice();
        }
    }

#if ENABLE_INPUT_SYSTEM
    static Key KeySpace() => Key.Space;
#else
    static KeyCode KeySpace() => KeyCode.Space;
#endif

    // ---------- desenho: tela da turnê (mapa + cartaz do show) ----------
    static Vector2 MapPoint(Vector2 lonLat)
        => new Vector2(0.0234f + (lonLat.x + 73.99f) / 39.2f * 0.8981f, 0.0377f + (5.27f - lonLat.y) / 39.02f * 0.9249f);

    Vector2 vanScreen = new Vector2(-1, -1);   // posição animada da van no mapa

    // capítulos na ordem: índice do primeiro show de cada um
    List<int> ChapterStarts()
    {
        var l = new List<int>();
        for (int k = 0; k < Career.Length; k++) if (k == 0 || Career[k].chapter != Career[k - 1].chapter) l.Add(k);
        return l;
    }
    int ChapterOf(int k) { var cs = ChapterStarts(); int c = 0; for (int i = 0; i < cs.Count; i++) if (cs[i] <= k) c = i; return c; }
    static string ChapterName(CareerShow s) => s.chapter == "FINAL" ? "Festival" : s.title;
    static string ChapterLabel(CareerShow s) => s.chapter == "PRÓLOGO" ? "Prólogo" : s.chapter == "FINAL" ? "Final" : "Capítulo " + s.chapter.Substring(s.chapter.Length - 1);

    string MissionText(CareerShow s)
    {
        switch (s.goal)
        {
            case GoalStars: return $"Faça {s.value:0} estrelas ou mais";
            case GoalStreak: return $"Acerte {s.value:0} notas seguidas";
            case GoalAccuracy: return $"Acerte {s.value:0}% das notas";
            case GoalRival: return "Faça mais pontos que Os Plugados";
            case GoalNoRed: return "Não deixe o público esfriar";
            default: return $"Complete {s.value:0} frases de Poder Estelar";
        }
    }

    // onde fica o nome da cidade no mapa: 0 direita, 1 esquerda, 2 embaixo, 3 em cima
    static int LabelDir(int k)
    {
        string c = Career[k].city;
        if (c == "Brasília") return 3;
        if (c == "São Paulo") return 2;
        if (c == "Goiânia" || c == "Belo Horizonte" || Career[k].lonLat.x < -45f) return 1;
        return 0;
    }

    void DrawCareer(float u0)
    {
        float u = Mathf.Min(u0, Screen.width / 1920f);
        LoadKitFonts();
        MakeLoadingTextures();
        if (starTex == null) starTex = StarTex();
        int prog = CareerProg();
        CareerShow s = Career[careerSel];
        int selR = System.Array.IndexOf(RegionIds, s.region);
        Color acc = selR >= 0 ? RegionColors[selR] : AmberC;
        DrawDuotone(acc, 0.55f);
        Color paperT = PaperC;

        // ---------- topo ----------
        float X0 = 70 * u, X1 = Screen.width - 70 * u;
        Shadowed(new Rect(X0, 26 * u, 1000 * u, 90 * u), "Estrada Rock in Brazil", TStyle(fontDisplay, 64, TextAnchor.MiddleLeft, u), paperT);
        Shadowed(new Rect(X1 - 600 * u, 34 * u, 600 * u, 40 * u), CareerFans().ToString("N0") + " fãs", TStyle(fontDisplay, 36, TextAnchor.MiddleRight, u), AmberC);
        Shadowed(new Rect(X1 - 600 * u, 74 * u, 600 * u, 30 * u), $"{Mathf.Min(prog, Career.Length)} de {Career.Length} shows tocados",
                 TStyle(fontBody, 22, TextAnchor.MiddleRight, u), new Color(paperT.r, paperT.g, paperT.b, 0.7f));

        // ---------- mapa ----------
        float ms = Mathf.Min(Screen.height - 250 * u, 840 * u);
        Rect map = new Rect(X0 - 10 * u, 130 * u, ms, ms);
        if (mapShadow != null) Tex(new Rect(map.x + 10 * u, map.y + 16 * u, ms, ms), mapShadow, new Color(0, 0, 0, 0.55f));
        for (int r = 0; r < 5; r++)
            if (regionTex[r] != null)
            {
                bool visited = false;
                for (int k = 0; k < Career.Length && k <= prog; k++) if (Career[k].region == RegionIds[r]) visited = true;
                Color c = r == selR ? RegionColors[r] : visited ? Color.Lerp(RegionColors[r], NightC, 0.5f) : new Color(0.2f, 0.17f, 0.25f);
                c.a = 1f;
                Tex(map, regionTex[r], c);
            }
        System.Func<int, Vector2> NodePos = k =>
        {
            Vector2 p = MapPoint(Career[k].lonLat);
            return new Vector2(map.x + p.x * ms, map.y + p.y * ms);
        };
        // estrada
        for (int k = 1; k < Career.Length; k++)
        {
            if (Career[k].city == Career[k - 1].city) continue;
            Vector2 a = NodePos(k - 1), b = NodePos(k);
            float len = Vector2.Distance(a, b);
            bool done = k < prog, next = k == prog;
            float step = done ? 3f * u : 10f * u;
            int n = Mathf.Max(2, (int)(len / step));
            for (int d = 0; d <= n; d++)
            {
                float f = d / (float)n;
                Vector2 p = Vector2.Lerp(a, b, f);
                if (done) { float sz = 6 * u; Box(new Rect(p.x - sz / 2f, p.y - sz / 2f, sz, sz), AmberC); }
                else if (next)
                {
                    float flow = Mathf.Repeat(f * 5f - Time.time * 1.2f, 1f);
                    float sz = 5 * u;
                    Box(new Rect(p.x - sz / 2f, p.y - sz / 2f, sz, sz), new Color(paperT.r, paperT.g, paperT.b, 0.35f + 0.65f * (1f - flow)));
                }
                else { float sz = 3 * u; Box(new Rect(p.x - sz / 2f, p.y - sz / 2f, sz, sz), new Color(paperT.r, paperT.g, paperT.b, 0.18f)); }
            }
        }
        // cidades
        var drawn = new List<string>();
        for (int k = 0; k < Career.Length; k++)
        {
            if (drawn.Contains(Career[k].city)) continue;
            drawn.Add(Career[k].city);
            Vector2 pc = NodePos(k);
            bool open = false, done = true, here = Career[k].city == s.city;
            for (int j = 0; j < Career.Length; j++)
                if (Career[j].city == Career[k].city) { if (j <= prog) open = true; if (j >= prog) done = false; }
            float r = (here ? 13f : 9f) * u;
            if (here)
            {
                float pulse = Mathf.Repeat(Time.time * 0.8f, 1f);
                float pr = r + pulse * 26f * u;
                Tex(new Rect(pc.x - pr, pc.y - pr, pr * 2, pr * 2), ringTex, new Color(paperT.r, paperT.g, paperT.b, 0.8f * (1f - pulse)));
            }
            Tex(new Rect(pc.x - r - 3 * u, pc.y - r - 3 * u, 2 * r + 6 * u, 2 * r + 6 * u), discTex, NightC);
            Tex(new Rect(pc.x - r, pc.y - r, 2 * r, 2 * r), discTex, here ? paperT : done ? AmberC : open ? paperT : new Color(0.38f, 0.34f, 0.42f));
            string cityK = Career[k].city;
            // posição do nome: evita bater nas cidades vizinhas (Brasília/Goiânia, BH/Vitória/Rio, SP/Paraná)
            int dir = LabelDir(k);
            bool below = dir == 2, left = dir == 1, above = dir == 3;
            var ls = here ? TStyle(fontDisplay, 32, TextAnchor.MiddleLeft, u, false) : TStyle(fontBodyBold, 21, TextAnchor.MiddleLeft, u, false);
            ls.alignment = below ? TextAnchor.UpperCenter : above ? TextAnchor.LowerCenter : left ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
            Rect lr = below ? new Rect(pc.x - 150 * u, pc.y + r + 6 * u, 300 * u, 40 * u)
                    : above ? new Rect(pc.x - 150 * u, pc.y - r - 46 * u, 300 * u, 40 * u)
                    : left ? new Rect(pc.x - r - 12 * u - 300 * u, pc.y - 20 * u, 300 * u, 40 * u) : new Rect(pc.x + r + 12 * u, pc.y - 20 * u, 300 * u, 40 * u);
            if (here)
            {
                float lw2 = ls.CalcSize(new GUIContent(Career[k].city)).x + 24 * u;
                float lx2 = (below || above) ? pc.x - lw2 / 2f : left ? lr.xMax - lw2 + 12 * u : lr.x - 12 * u;
                Box(new Rect(lx2, lr.y + 2 * u, lw2, lr.height + 4 * u), new Color(InkC.r, InkC.g, InkC.b, 0.88f));
                Ink(lr, Career[k].city, ls, paperT);
            }
            else Shadowed(lr, Career[k].city, ls, open ? paperT : new Color(paperT.r, paperT.g, paperT.b, 0.45f));
            if (open && Event.current.type == EventType.MouseDown && Event.current.button == 0 && Vector2.Distance(Event.current.mousePosition, pc) < r + 14 * u)
            {
                int pick = -1;
                for (int j = 0; j < Career.Length && j <= prog; j++) if (Career[j].city == Career[k].city) pick = j;
                if (pick >= 0 && pick != careerSel) { careerSel = pick; FixDifficulty(1); CareerScenery(); }
                Event.current.Use();
            }
        }
        // a van vai andando até a cidade escolhida
        {
            int ld = LabelDir(careerSel);   // a van fica do lado oposto ao nome da cidade
            Vector2 target = NodePos(careerSel) + new Vector2(0f, ld == 2 ? -38 * u : 44 * u);
            if (vanScreen.x < 0) vanScreen = target;
            vanScreen = Vector2.Lerp(vanScreen, target, 1f - Mathf.Exp(-Time.deltaTime * 6f));
            float bob = Mathf.Abs(Mathf.Sin(Time.time * 6f)) * 3f * u;
            DrawVan(new Rect(vanScreen.x - 36 * u, vanScreen.y - 20 * u - bob, 72 * u, 38 * u), u);
        }

        // ---------- cartaz do show (papel colado, levemente torto) ----------
        float fx0 = map.xMax + 60 * u, fw = Mathf.Min(X1 - fx0, 820 * u), fh = Mathf.Min(map.height, 860 * u);
        Rect fl = new Rect(X1 - fw, 128 * u, fw, fh);
        Matrix4x4 old = GUI.matrix;
        GUIUtility.RotateAroundPivot(-1.2f, fl.center);
        Paper(fl, PaperC, u);
        Color ink = InkC, inkSoft = new Color(InkC.r, InkC.g, InkC.b, 0.62f);
        Color accInk = Color.Lerp(acc, InkC, 0.4f);
        float pad = 52 * u, x = fl.x + pad, w = fw - 2 * pad, y = fl.y + pad;
        int si = SongByFolder(s.folder);
        // foto (capa) com fita
        float art = Mathf.Min(236 * u, w * 0.36f);
        Rect ph = new Rect(x, y, art, art);
        Box(new Rect(ph.x - 10 * u, ph.y - 10 * u, art + 20 * u, art + 20 * u), new Color(1f, 0.99f, 0.96f));
        if (si >= 0 && songs[si].albumArt != null) GUI.DrawTexture(ph, songs[si].albumArt); else Box(ph, Color.Lerp(acc, InkC, 0.3f));
        Tape(new Vector2(ph.x + 6 * u, ph.y - 4 * u), 110 * u, 30 * u, -38f);
        Tape(new Vector2(ph.xMax - 6 * u, ph.y - 4 * u), 110 * u, 30 * u, 38f);
        // ao lado da foto: capítulo e posição na turnê
        float cx = ph.xMax + 44 * u, cw = fl.xMax - pad - cx;
        Ink(new Rect(cx, y, cw, 30 * u), ChapterLabel(s), TStyle(fontBodyBold, 24, TextAnchor.MiddleLeft, u), accInk);
        Ink(new Rect(cx, y + 30 * u, cw, 50 * u), ChapterName(s), TStyle(fontDisplay, 40, TextAnchor.MiddleLeft, u), ink);
        Ink(new Rect(cx, y + 86 * u, cw, 30 * u), $"Show {careerSel + 1} de {Career.Length}", TStyle(fontBody, 22, TextAnchor.MiddleLeft, u), inkSoft);
        if (careerSel < prog)
        {
            int best = CareerStars(careerSel);
            for (int i = 0; i < 5; i++) Tex(new Rect(cx + i * 34 * u, y + 130 * u, 28 * u, 28 * u), starTex, i < best ? Color.Lerp(AmberC, InkC, 0.15f) : new Color(InkC.r, InkC.g, InkC.b, 0.15f));
            Ink(new Rect(cx, y + 166 * u, cw, 28 * u), PlayerPrefs.GetInt("car_fa_" + careerSel, 0).ToString("N0") + " fãs neste show", TStyle(fontBody, 20, TextAnchor.MiddleLeft, u), inkSoft);
        }
        else Ink(new Rect(cx, y + 128 * u, cw, 60 * u), "Show inédito", TStyle(fontBodyBold, 24, TextAnchor.MiddleLeft, u), accInk);
        // pilha de baixo, presa no rodapé do cartaz
        float bh = 84 * u, segH = 54 * u;
        float playY = fl.yMax - pad - bh;
        float diffY = playY - 26 * u - segH;
        float missY = diffY - 30 * u - 48 * u;
        // de cima pra baixo: local (título do cartaz), cidade, música
        y = ph.yMax + 26 * u;
        var cityS = TStyle(fontBodyBold, 30, TextAnchor.UpperLeft, u, false);
        var songS = TStyle(fontBody, 26, TextAnchor.UpperLeft, u, false);
        float venueMax = missY - 24 * u - y - 40 * u - 42 * u;
        var venueS = FitStyle(fontDisplay, 96, 48, s.venue, w, venueMax, TextAnchor.UpperLeft, u);
        float vh = Mathf.Min(venueS.CalcHeight(new GUIContent(s.venue), w), venueMax);
        Ink(new Rect(x, y, w, vh), s.venue, venueS, ink);
        y += vh;
        Ink(new Rect(x, y, w, 40 * u), s.city, cityS, inkSoft);
        y += 42 * u;
        if (si >= 0) Ink(new Rect(x, y, w, 36 * u), metas[si].name + ", de " + metas[si].artist, songS, ink);
        // missão marcada com caneta marca-texto
        var ms2 = TStyle(fontBodyBold, 28, TextAnchor.MiddleLeft, u, false);
        string mission = "Missão: " + MissionText(s);
        float mw = Mathf.Min(w, ms2.CalcSize(new GUIContent(mission)).x + 28 * u);
        Box(new Rect(x - 8 * u, missY + 2 * u, mw, 44 * u), new Color(AmberC.r, AmberC.g, AmberC.b, 0.75f));
        Ink(new Rect(x + 6 * u, missY, w, 48 * u), mission, ms2, ink);
        // dificuldade (controle segmentado)
        if (si >= 0)
        {
            SongMeta sm = metas[si];
            float segW = w / 4f;
            Box(new Rect(x, diffY, w, segH), new Color(InkC.r, InkC.g, InkC.b, 0.07f));
            for (int d = 0; d < 4; d++)
            {
                bool has = sm.counts.ContainsKey((Difficulty)d) || sm.counts.Count == 0;
                bool on = (int)selectedDifficulty == d;
                Rect sr = new Rect(x + d * segW, diffY, segW, segH);
                if (on) Box(sr, ink);
                Ink(sr, DiffNames[d], TStyle(fontBodyBold, 24, TextAnchor.MiddleCenter, u), on ? PaperC : has ? ink : new Color(InkC.r, InkC.g, InkC.b, 0.3f));
                if (has && GUI.Button(sr, GUIContent.none, GUIStyle.none)) selectedDifficulty = (Difficulty)d;
            }
        }
        // ação principal
        bool chapterStart = careerSel == 0 || Career[careerSel - 1].chapter != s.chapter;
        string playLabel = !CareerPreSeen(careerSel) && chapterStart ? "Começar o capítulo" : "Subir no palco";
        Rect play = new Rect(x, playY, CareerPreSeen(careerSel) ? w * 0.64f : w, bh);
        if (FlatButton(play, playLabel, AmberC, InkC, TStyle(fontDisplay, 40, TextAnchor.MiddleCenter, u))) CareerPlay(careerSel);
        if (CareerPreSeen(careerSel))
        {
            Rect story = new Rect(play.xMax + 16 * u, play.y, w - play.width - 16 * u, bh);
            if (FlatButton(story, "Rever a história", new Color(InkC.r, InkC.g, InkC.b, 0.08f), InkC, TStyle(fontBodyBold, 24, TextAnchor.MiddleCenter, u))) OpenDialogue(careerSel, 0, false);
        }
        GUI.matrix = old;

        // ---------- capítulos (linha do tempo) ----------
        var starts = ChapterStarts();
        int ch = ChapterOf(careerSel);
        float ty = Screen.height - 98 * u, segw = (X1 - X0) / starts.Count;
        for (int c = 0; c < starts.Count; c++)
        {
            int first = starts[c], last = c + 1 < starts.Count ? starts[c + 1] - 1 : Career.Length - 1;
            bool done = prog > last, open = prog >= first, cur = c == ch;
            Rect it = new Rect(X0 + c * segw, ty, segw - 12 * u, 50 * u);
            Box(new Rect(it.x, it.y, it.width, cur ? 5 * u : 3 * u), cur ? acc : done ? AmberC : new Color(paperT.r, paperT.g, paperT.b, open ? 0.5f : 0.15f));
            Color tc = cur ? paperT : open ? new Color(paperT.r, paperT.g, paperT.b, 0.75f) : new Color(paperT.r, paperT.g, paperT.b, 0.3f);
            Shadowed(new Rect(it.x, it.y + 10 * u, it.width, 34 * u), ChapterName(Career[first]), TStyle(cur ? fontBodyBold : fontBody, 22, TextAnchor.MiddleLeft, u, false), tc);
            if (open && GUI.Button(it, GUIContent.none, GUIStyle.none)) { careerSel = Mathf.Min(first, Career.Length - 1); FixDifficulty(1); CareerScenery(); }
        }
        // rodapé
        Shadowed(new Rect(X0, Screen.height - 44 * u, 1300 * u, 30 * u), "Setas escolhem o show e a dificuldade. Enter toca, Tab revê a história, Esc volta.",
                 TStyle(fontBody, 19, TextAnchor.MiddleLeft, u), new Color(paperT.r, paperT.g, paperT.b, 0.45f));
        bool confirming = Time.time < resetConfirmUntil;
        Rect rb = new Rect(X1 - 360 * u, Screen.height - 46 * u, 360 * u, 34 * u);
        Shadowed(rb, confirming ? "Clique de novo para apagar tudo" : "Apagar progresso", TStyle(fontBodyBold, 19, TextAnchor.MiddleRight, u),
                 confirming ? new Color(1f, 0.45f, 0.4f) : new Color(paperT.r, paperT.g, paperT.b, 0.45f));
        if (GUI.Button(rb, GUIContent.none, GUIStyle.none)) ResetCareer();
    }

    // a Jurema: van velha da banda (amarela com faixa laranja)
    void DrawVan(Rect r, float u)
    {
        Color body = new Color(0.98f, 0.86f, 0.3f), dark = new Color(0.1f, 0.08f, 0.1f), glass = new Color(0.55f, 0.82f, 1f);
        Tex(new Rect(r.x - r.width * 0.1f, r.yMax - r.height * 0.25f, r.width * 1.2f, r.height * 0.4f), discTex, new Color(0, 0, 0, 0.45f));
        Panel(new Rect(r.x, r.y, r.width, r.height * 0.8f), dark);
        Panel(new Rect(r.x + 2 * u, r.y + 2 * u, r.width - 4 * u, r.height * 0.8f - 4 * u), body);
        Box(new Rect(r.x + 2 * u, r.y + r.height * 0.45f, r.width - 4 * u, r.height * 0.11f), new Color(0.9f, 0.4f, 0.15f));
        Panel(new Rect(r.x + r.width * 0.08f, r.y + r.height * 0.1f, r.width * 0.25f, r.height * 0.28f), glass);
        Panel(new Rect(r.x + r.width * 0.37f, r.y + r.height * 0.1f, r.width * 0.25f, r.height * 0.28f), glass);
        Panel(new Rect(r.x + r.width * 0.68f, r.y + r.height * 0.1f, r.width * 0.25f, r.height * 0.28f), glass);
        Box(new Rect(r.xMax - 4 * u, r.y + r.height * 0.55f, 4 * u, r.height * 0.1f), new Color(1f, 1f, 0.7f));   // farol
        float w = r.height * 0.42f;
        Tex(new Rect(r.x + r.width * 0.12f, r.yMax - w, w, w), discTex, dark);
        Tex(new Rect(r.x + r.width * 0.88f - w, r.yMax - w, w, w), discTex, dark);
        Tex(new Rect(r.x + r.width * 0.12f + w * 0.3f, r.yMax - w * 0.7f, w * 0.4f, w * 0.4f), discTex, new Color(0.6f, 0.6f, 0.65f));
        Tex(new Rect(r.x + r.width * 0.88f - w * 0.7f, r.yMax - w * 0.7f, w * 0.4f, w * 0.4f), discTex, new Color(0.6f, 0.6f, 0.65f));
    }

    void DrawLock(Rect r)
    {
        Color c = new Color(0.6f, 0.6f, 0.66f);
        Tex(new Rect(r.x + r.width * 0.12f, r.y, r.width * 0.76f, r.height * 0.7f), ringTex, c);
        Panel(new Rect(r.x, r.y + r.height * 0.4f, r.width, r.height * 0.6f), c);
    }

    // ---------- desenho: conversa (estilo "visual novel") ----------
    readonly List<string> dlgCast = new List<string>();
    float dlgTitleUntil;      // cartão de abertura do capítulo
    bool dlgGoalCard;         // cartão da meta antes de tocar
    int dlgLastBlip;
    AudioSource blipSrc;
    AudioClip blipClip;
    static readonly string[] BandNames = { "Você", "Lia", "Tonhão", "Kadu" };

    void PrepareCast()
    {
        dlgCast.Clear();
        if (dlgLines == null) return;
        foreach (string l in dlgLines)
        {
            if (l.StartsWith("?")) continue;
            string who = LineSpeaker(l);
            if (who != "" && !dlgCast.Contains(who)) dlgCast.Add(who);
        }
    }

    AudioClip MakeBlipClip()
    {
        int rate = 44100, n = (int)(rate * 0.035f);
        var data = new float[n];
        float ph = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            ph = (ph + 620f / rate) % 1f;
            data[i] = (ph < 0.5f ? 0.22f : -0.22f) * Mathf.Exp(-t * 70f);
        }
        AudioClip c = AudioClip.Create("Blip", n, 1, rate, false);
        c.SetData(data, 0);
        return c;
    }

    // "voz" de cada personagem enquanto o texto aparece
    void UpdateDialogueBlips()
    {
        if (dlgLines == null || dlgLine >= dlgLines.Length || dlgChoosing || dlgGoalCard || Time.time < dlgTitleUntil) return;
        string who = LineSpeaker(dlgLines[dlgLine]);
        if (who == "") return;
        int shown = Mathf.Min(DlgChars, LineText(dlgLines[dlgLine]).Length);
        if (shown >= LineText(dlgLines[dlgLine]).Length) return;
        if (shown / 3 == dlgLastBlip / 3) return;
        dlgLastBlip = shown;
        if (blipSrc == null) { blipSrc = gameObject.AddComponent<AudioSource>(); blipSrc.playOnAwake = false; }
        if (blipClip == null) blipClip = MakeBlipClip();
        float pitch = who == "Tonhão" || who == "Seu Zé" || who == "Locutor" ? 0.75f : who == "Lia" || who == "DJ Rayane" ? 1.35f : who == "Vicente" ? 0.85f : who == "Bruno Plug" ? 1.2f : 1.05f;
        blipSrc.pitch = pitch * Random.Range(0.95f, 1.05f);
        blipSrc.PlayOneShot(blipClip, 0.35f * Mathf.Max(0.3f, musicVolume));
    }

    void DrawDialogue(float u0)
    {
        float u = Mathf.Min(u0, Screen.width / 1920f);
        LoadKitFonts();
        if (dlgLines == null) SetupDialogue();
        if (careerDlgShow < 0 && !dlgGoalCard) { DrawDuotone(AmberC, 0.6f); return; }
        int showIdx = careerDlgShow >= 0 ? careerDlgShow : careerSel;
        CareerShow s = Career[showIdx];
        int rr = System.Array.IndexOf(RegionIds, s.region);
        Color acc = rr >= 0 ? RegionColors[rr] : AmberC;
        DrawBackdrop(0.42f, 0.04f);
        Color paperT = PaperC;

        // faixa de cinema em cima
        Box(new Rect(0, 0, Screen.width, 64 * u), new Color(0, 0, 0, 0.88f));
        Shadowed(new Rect(40 * u, 12 * u, 1200 * u, 40 * u), ChapterLabel(s) + ": " + (careerDlgKind == 2 ? "final alternativo" : ChapterName(s)),
                 TStyle(fontBodyBold, 24, TextAnchor.MiddleLeft, u, false), acc);
        Shadowed(new Rect(Screen.width - 640 * u, 12 * u, 600 * u, 40 * u), s.city, TStyle(fontBody, 24, TextAnchor.MiddleRight, u, false), new Color(paperT.r, paperT.g, paperT.b, 0.7f));

        // ---------- cartão da meta (antes de tocar): bilhete de papel ----------
        if (dlgGoalCard)
        {
            Box(new Rect(0, 64 * u, Screen.width, Screen.height), new Color(0, 0, 0, 0.5f));
            float gw = Mathf.Min(980 * u, Screen.width - 120 * u), gh = 570 * u;
            Rect g = new Rect((Screen.width - gw) / 2f, (Screen.height - gh) / 2f + 10 * u, gw, gh);
            Matrix4x4 old = GUI.matrix;
            GUIUtility.RotateAroundPivot(-1f, g.center);
            Paper(g, PaperC, u);
            int si = SongByFolder(s.folder);
            float pad = 50 * u, art = 230 * u;
            Rect ph = new Rect(g.x + pad, g.y + pad, art, art);
            Box(new Rect(ph.x - 9 * u, ph.y - 9 * u, art + 18 * u, art + 18 * u), new Color(1f, 0.99f, 0.96f));
            if (si >= 0 && songs[si].albumArt != null) GUI.DrawTexture(ph, songs[si].albumArt);
            Tape(new Vector2(ph.center.x, ph.y - 6 * u), 120 * u, 30 * u, -4f);
            float tx = ph.xMax + 44 * u, tw = g.xMax - pad - tx;
            Ink(new Rect(tx, g.y + pad - 4 * u, tw, 32 * u), s.venue + ", " + s.city, TStyle(fontBodyBold, 24, TextAnchor.MiddleLeft, u, false), Color.Lerp(acc, InkC, 0.4f));
            if (si >= 0)
            {
                var ts = FitStyle(fontDisplay, 72, 40, metas[si].name, tw, 120 * u, TextAnchor.UpperLeft, u);
                float th = Mathf.Min(ts.CalcHeight(new GUIContent(metas[si].name), tw), 120 * u);
                Ink(new Rect(tx, g.y + pad + 30 * u, tw, th), metas[si].name, ts, InkC);
                Ink(new Rect(tx, g.y + pad + 34 * u + th, tw, 36 * u), metas[si].artist, TStyle(fontBody, 28, TextAnchor.UpperLeft, u, false), new Color(InkC.r, InkC.g, InkC.b, 0.7f));
            }
            var ms = TStyle(fontBodyBold, 30, TextAnchor.MiddleLeft, u, false);
            string mission = "Missão: " + MissionText(s);
            float my = ph.yMax + 40 * u;
            float mw = Mathf.Min(gw - 2 * pad, ms.CalcSize(new GUIContent(mission)).x + 28 * u);
            Box(new Rect(g.x + pad - 8 * u, my + 2 * u, mw, 48 * u), new Color(AmberC.r, AmberC.g, AmberC.b, 0.75f));
            Ink(new Rect(g.x + pad + 6 * u, my, gw, 52 * u), mission, ms, InkC);
            Rect pb = new Rect(g.x + pad, g.yMax - pad - 80 * u, gw - 2 * pad, 80 * u);
            if (FlatButton(pb, "Subir no palco", AmberC, InkC, TStyle(fontDisplay, 40, TextAnchor.MiddleCenter, u))) { dlgGoalCard = false; StartCareerShow(showIdx); }
            GUI.matrix = old;
            Shadowed(new Rect(0, Screen.height - 48 * u, Screen.width, 34 * u), "Enter sobe no palco. Esc volta para a turnê.", TStyle(fontBody, 20, TextAnchor.MiddleCenter, u), new Color(paperT.r, paperT.g, paperT.b, 0.6f));
            return;
        }
        if (dlgLine >= dlgLines.Length) return;

        // ---------- abertura do capítulo ----------
        if (Time.time < dlgTitleUntil)
        {
            float left = dlgTitleUntil - Time.time, total = 2.8f, k = total - left;
            float a = Mathf.Clamp01(k * 2.5f) * Mathf.Clamp01(left * 2.5f);
            Box(new Rect(0, 0, Screen.width, Screen.height), new Color(NightC.r, NightC.g, NightC.b, 0.9f * Mathf.Clamp01(left * 2.5f)));
            float cy = Screen.height * 0.34f;
            Shadowed(new Rect(0, cy, Screen.width, 44 * u), ChapterLabel(s), TStyle(fontBodyBold, 32, TextAnchor.MiddleCenter, u), new Color(acc.r, acc.g, acc.b, a));
            float rise = (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k * 1.6f))) * 30 * u;
            Shadowed(new Rect(0, cy + 44 * u + rise, Screen.width, 170 * u), careerDlgKind == 2 ? "Final alternativo" : ChapterName(s), TStyle(fontDisplay, 128, TextAnchor.MiddleCenter, u, false), new Color(paperT.r, paperT.g, paperT.b, a));
            Box(new Rect(Screen.width / 2f - 160 * u * Mathf.Clamp01(k * 2f), cy + 224 * u, 320 * u * Mathf.Clamp01(k * 2f), 4 * u), new Color(acc.r, acc.g, acc.b, a));
            Shadowed(new Rect(0, cy + 240 * u, Screen.width, 44 * u), s.city, TStyle(fontBody, 30, TextAnchor.MiddleCenter, u), new Color(paperT.r, paperT.g, paperT.b, 0.8f * a));
            return;
        }

        string line = dlgLines[dlgLine];
        float bw = Mathf.Min(1560 * u, Screen.width - 120 * u), bh = 230 * u;
        Rect box = new Rect((Screen.width - bw) / 2f, Screen.height - bh - 44 * u, bw, bh);
        string who = dlgChoosing ? "" : LineSpeaker(line);

        // ---------- personagens em cena (banda à esquerda, os outros à direita) ----------
        float phh = Mathf.Min(500 * u, Screen.height * 0.5f);
        int li = 0, ri = 0;
        for (int pass = 0; pass < 2; pass++)
        {
            li = 0; ri = 0;
            foreach (string c in dlgCast)
            {
                bool band = System.Array.IndexOf(BandNames, c) >= 0;
                int idx = band ? li++ : ri++;
                bool talking = c == who;
                if ((pass == 1) != talking) continue;   // quem fala é desenhado por último (na frente)
                // boca mexendo enquanto o texto aparece
                bool typing = talking && DlgChars < LineText(line).Length;
                Texture2D bt = Bust(c, typing && ((int)(Time.time * 9f)) % 2 == 0);
                float h = phh * (talking ? 1.06f : 0.95f), w = h * bt.width / Mathf.Max(1f, bt.height);
                float bob = talking ? Mathf.Sin(Time.time * 3f) * 4f * u + beatPulse * 2f * u : 0f;
                float x = band ? box.x - 30 * u + idx * 215 * u : box.xMax + 30 * u - w - idx * 215 * u;
                float yb = box.y + 34 * u - h + bob;
                Color tint = talking ? Color.white : new Color(0.38f, 0.36f, 0.46f, 1f);
                if (!band)
                {
                    Matrix4x4 old = GUI.matrix;
                    GUIUtility.ScaleAroundPivot(new Vector2(-1f, 1f), new Vector2(x + w / 2f, yb + h / 2f));
                    Tex(new Rect(x, yb, w, h), bt, tint);
                    GUI.matrix = old;
                }
                else Tex(new Rect(x, yb, w, h), bt, tint);
            }
        }

        // ---------- escolha ----------
        if (dlgChoosing)
        {
            Box(new Rect(0, 64 * u, Screen.width, Screen.height), new Color(0, 0, 0, 0.5f));
            string[] parts = line.Split('|');
            Shadowed(new Rect(0, Screen.height * 0.28f, Screen.width, 120 * u), "O que a banda decide?", TStyle(fontDisplay, 84, TextAnchor.MiddleCenter, u), paperT);
            for (int i = 0; i < 2; i++)
            {
                string opt = parts.Length > i + 1 ? parts[i + 1] : "";
                bool sel = dlgChoice == i;
                Rect ob = new Rect(Screen.width / 2f - 560 * u + i * 580 * u, Screen.height * 0.28f + 150 * u, 540 * u, 110 * u);
                if (sel) Box(new Rect(ob.x - 6 * u, ob.y - 6 * u, ob.width + 12 * u, ob.height + 12 * u), paperT);
                Color fill = i == 0 ? AmberC : new Color(0.62f, 0.18f, 0.2f);
                if (!sel) fill = Color.Lerp(fill, NightC, 0.45f);
                if (FlatButton(ob, opt, fill, i == 0 ? InkC : paperT, TStyle(fontDisplay, 40, TextAnchor.MiddleCenter, u))) { dlgChoice = i; DialogueAdvance(); }
            }
            Shadowed(new Rect(0, Screen.height - 44 * u, Screen.width, 30 * u), "Setas escolhem, Enter confirma.", TStyle(fontBody, 20, TextAnchor.MiddleCenter, u), new Color(paperT.r, paperT.g, paperT.b, 0.6f));
            return;
        }

        string text = LineText(line);
        int shown = Mathf.Clamp(DlgChars, 0, text.Length);
        if (who == "")
        {
            // narrador: legenda de cinema no meio da tela
            float na = Mathf.Clamp01((Time.time - dlgStart) * 4f);
            Rect band = new Rect(0, Screen.height * 0.4f, Screen.width, 190 * u);
            for (int k = 0; k < 10; k++)
            {
                float a = 0.8f * Mathf.Sin((k + 0.5f) / 10f * Mathf.PI);
                Box(new Rect(0, band.y + k * band.height / 10f, Screen.width, band.height / 10f + 1), new Color(0, 0, 0, a * na));
            }
            Shadowed(new Rect(Screen.width * 0.14f, band.y, Screen.width * 0.72f, band.height), text.Substring(0, shown),
                     TStyle(fontBody, 38, TextAnchor.MiddleCenter, u), new Color(paperT.r, paperT.g, paperT.b, na));
        }
        else
        {
            bool bandSide = System.Array.IndexOf(BandNames, who) >= 0;
            Color sc = SpeakerColor(who);
            Box(new Rect(box.x, box.y, box.width, box.height), new Color(NightC.r, NightC.g, NightC.b, 0.93f));
            Box(new Rect(box.x, box.y, box.width, 5 * u), sc);
            var tagS = TStyle(fontDisplay, 36, TextAnchor.MiddleCenter, u, false);
            float nw = tagS.CalcSize(new GUIContent(who)).x + 56 * u;
            Rect tag = new Rect(bandSide ? box.x + 40 * u : box.xMax - 40 * u - nw, box.y - 34 * u, nw, 58 * u);
            Box(tag, sc);
            Ink(tag, who, tagS, paperT);
            Shadowed(new Rect(box.x + 52 * u, box.y + 48 * u, box.width - 104 * u, box.height - 70 * u), text.Substring(0, shown),
                     TStyle(fontBody, 36, TextAnchor.UpperLeft, u), paperT);
            if (shown >= text.Length)
                Shadowed(new Rect(box.xMax - 80 * u, box.yMax - 56 * u, 50 * u, 40 * u), "▼", Style(24, FontStyle.Bold, TextAnchor.MiddleCenter, u),
                         new Color(1, 1, 1, 0.5f + 0.5f * Mathf.Sin(Time.time * 6f)));
        }
        if (GUI.Button(new Rect(0, 64 * u, Screen.width, Screen.height - 64 * u), GUIContent.none, GUIStyle.none)) DialogueAdvance();
        Shadowed(new Rect(0, Screen.height - 38 * u, Screen.width - 40 * u, 30 * u), $"{dlgLine + 1} de {dlgLines.Length}. Enter ou clique continua, Esc pula.",
                 TStyle(fontBody, 18, TextAnchor.MiddleRight, u), new Color(paperT.r, paperT.g, paperT.b, 0.55f));
    }

    static Color SpeakerColor(string who)
    {
        switch (who)
        {
            case "Você": return new Color(0.85f, 0.2f, 0.2f);
            case "Lia": return new Color(0.9f, 0.65f, 0.1f);
            case "Tonhão": return new Color(0.15f, 0.65f, 0.3f);
            case "Kadu": return new Color(0.2f, 0.45f, 0.9f);
            case "Vicente": return new Color(0.35f, 0.25f, 0.45f);
            case "Bruno Plug": return new Color(0.9f, 0.25f, 0.6f);
            case "Seu Zé": return new Color(0.6f, 0.38f, 0.18f);
            case "DJ Rayane": return new Color(0.55f, 0.2f, 0.85f);
            default: return new Color(0.4f, 0.4f, 0.5f);
        }
    }

    // ---------- retratos desenhados por código ----------
    class PortraitSpec
    {
        public Color skin, hair, shirt, bg;
        public int hairStyle;     // 0 curto espetado, 1 longo cacheado, 2 careca, 3 bagunçado, 4 penteado pra trás, 5 moicano, 6 coque
        public bool beard, glasses, shades, tie, hat, cowboy, headphones, mustache, earrings;
        public float wide = 1f;
    }

    static PortraitSpec SpecFor(string who)
    {
        var p = new PortraitSpec { skin = new Color(0.78f, 0.58f, 0.43f), hair = new Color(0.08f, 0.06f, 0.05f), shirt = new Color(0.4f, 0.4f, 0.5f), bg = SpeakerColor(who) };
        switch (who)
        {
            case "Você": p.shirt = new Color(0.12f, 0.12f, 0.14f); p.hairStyle = 0; break;
            case "Lia": p.skin = new Color(0.6f, 0.4f, 0.28f); p.hairStyle = 1; p.shirt = new Color(0.95f, 0.8f, 0.2f); p.earrings = true; break;
            case "Tonhão": p.skin = new Color(0.4f, 0.26f, 0.18f); p.hairStyle = 2; p.beard = true; p.shirt = new Color(0.15f, 0.55f, 0.3f); p.wide = 1.25f; break;
            case "Kadu": p.skin = new Color(0.95f, 0.8f, 0.68f); p.hair = new Color(0.9f, 0.75f, 0.35f); p.hairStyle = 3; p.glasses = true; p.shirt = new Color(0.2f, 0.4f, 0.85f); break;
            case "Vicente": p.skin = new Color(0.92f, 0.78f, 0.66f); p.hair = new Color(0.7f, 0.7f, 0.72f); p.hairStyle = 4; p.shades = true; p.tie = true; p.shirt = new Color(0.08f, 0.08f, 0.1f); break;
            case "Bruno Plug": p.skin = new Color(0.93f, 0.8f, 0.7f); p.hair = new Color(1f, 0.3f, 0.65f); p.hairStyle = 5; p.shirt = new Color(0.1f, 0.1f, 0.12f); break;
            case "Seu Zé": p.skin = new Color(0.62f, 0.42f, 0.3f); p.hair = new Color(0.9f, 0.9f, 0.9f); p.hairStyle = 2; p.mustache = true; p.hat = true; p.shirt = new Color(0.85f, 0.78f, 0.62f); break;
            case "DJ Rayane": p.skin = new Color(0.55f, 0.36f, 0.25f); p.hairStyle = 6; p.headphones = true; p.shirt = new Color(0.3f, 0.95f, 0.5f); p.earrings = true; break;
            case "Locutor": p.cowboy = true; p.mustache = true; p.hairStyle = 2; p.shirt = new Color(0.6f, 0.2f, 0.15f); p.wide = 1.15f; break;
        }
        return p;
    }

    Texture2D Portrait(string who) => PortraitTex(who, false);
    // personagens desenhados (Resources/Personagens/<nome>_normal.png e _fala.png); sem os arquivos, usa o desenho por código
    readonly Dictionary<string, Texture2D> artCache = new Dictionary<string, Texture2D>();
    static string CharSlug(string who)
    {
        switch (who)
        {
            case "Você": return "voce"; case "Lia": return "lia"; case "Tonhão": return "tonhao"; case "Kadu": return "kadu";
            case "Vicente": return "vicente"; case "Bruno Plug": return "bruno"; case "Seu Zé": return "seuze";
            case "DJ Rayane": return "rayane"; case "Locutor": return "locutor"; default: return "";
        }
    }
    Texture2D CharArt(string who, bool talking)
    {
        string key = CharSlug(who) + (talking ? "_fala" : "_normal");
        if (!artCache.TryGetValue(key, out Texture2D t))
        {
            t = CharSlug(who) == "" ? null : Resources.Load<Texture2D>("Personagens/" + key);
            artCache[key] = t;
        }
        return t;
    }
    Texture2D Bust(string who) => Bust(who, false);
    Texture2D Bust(string who, bool talking)
    {
        Texture2D t = CharArt(who, talking);
        if (t == null && talking) t = CharArt(who, false);
        return t != null ? t : PortraitTex(who, true);
    }
    static bool pClip = true;

    Texture2D PortraitTex(string who, bool bust)
    {
        string key = bust ? who + "#busto" : who;
        if (portraitCache.TryGetValue(key, out Texture2D cached) && cached != null) return cached;
        const int N = 192;
        var px = new Color[N * N];
        PortraitSpec p = SpecFor(who);
        pClip = !bust;
        // fundo: círculo com degradê na cor do personagem
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float dx = (x - N / 2f) / (N / 2f), dy = (y - N / 2f) / (N / 2f);
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01((0.98f - d) * N / 2f);
                Color c = Color.Lerp(p.bg * 1.15f, p.bg * 0.45f, (1f - (y / (float)N)) * 0.9f);
                c.a = bust ? 0f : a;
                px[y * N + x] = c;
            }
        // y cresce pra cima (textura): cabeça em cima, corpo embaixo
        float cx = N / 2f;
        System.Action<float, float, float, float, Color> E = (ex, ey, rx, ry, col) => PEllipse(px, N, ex, ey, rx, ry, col);
        // cabelo longo atrás
        if (p.hairStyle == 1) { E(cx, 108, 54, 62, p.hair); E(cx - 40, 80, 22, 40, p.hair); E(cx + 40, 80, 22, 40, p.hair); }
        if (p.hairStyle == 6) E(cx, 160, 22, 18, p.hair);   // coque
        // corpo e pescoço
        E(cx, 8, 70 * p.wide, 52, p.shirt);
        if (bust) { PRect(px, N, cx - 66 * p.wide, 0, cx + 66 * p.wide, 14, p.shirt); E(cx, 30, 64 * p.wide, 30, p.shirt); }
        E(cx, 48, 16, 20, p.skin * 0.9f);
        if (p.tie)
        {
            PTri(px, N, cx - 20, 58, cx + 20, 58, cx, 20, new Color(0.95f, 0.95f, 0.95f));
            PTri(px, N, cx - 7, 52, cx + 7, 52, cx, 10, new Color(0.8f, 0.1f, 0.15f));
        }
        // cabeça e orelhas
        E(cx - 40, 104, 9, 13, p.skin * 0.95f); E(cx + 40, 104, 9, 13, p.skin * 0.95f);
        E(cx, 106, 40, 48, p.skin);
        if (p.earrings) { E(cx - 41, 88, 4, 4, new Color(1f, 0.85f, 0.2f)); E(cx + 41, 88, 4, 4, new Color(1f, 0.85f, 0.2f)); }
        // barba
        if (p.beard) { E(cx, 80, 38, 26, p.hair); E(cx, 74, 24, 14, p.hair); E(cx, 84, 14, 5, p.skin * 0.7f); }
        // olhos, sobrancelhas, boca
        Color eye = new Color(0.08f, 0.06f, 0.06f);
        E(cx - 15, 110, 6, 7, Color.white); E(cx + 15, 110, 6, 7, Color.white);
        E(cx - 14, 109, 3.5f, 4.5f, eye); E(cx + 16, 109, 3.5f, 4.5f, eye);
        Color brow = p.hairStyle == 2 && !p.beard ? p.skin * 0.55f : p.hair * 0.9f;
        E(cx - 15, 122, 10, 2.5f, brow); E(cx + 15, 122, 10, 2.5f, brow);
        E(cx, 98, 4, 6, p.skin * 0.85f);   // nariz
        if (!p.beard) { E(cx, 84, 12, 4, new Color(0.45f, 0.15f, 0.15f)); E(cx, 86, 11, 2.5f, p.skin); }
        if (p.mustache) E(cx, 90, 16, 5, p.hair);
        if (p.glasses)
        {
            Color g = new Color(0.1f, 0.1f, 0.12f);
            PRing(px, N, cx - 15, 110, 12, 2.5f, g); PRing(px, N, cx + 15, 110, 12, 2.5f, g);
            PRect(px, N, cx - 4, 110, cx + 4, 112, g);
        }
        if (p.shades) { E(cx - 15, 110, 13, 8, new Color(0.05f, 0.05f, 0.08f)); E(cx + 15, 110, 13, 8, new Color(0.05f, 0.05f, 0.08f)); PRect(px, N, cx - 4, 112, cx + 4, 114, new Color(0.05f, 0.05f, 0.08f)); }
        // cabelo
        switch (p.hairStyle)
        {
            case 0: E(cx, 146, 40, 16, p.hair); for (int i = -3; i <= 3; i++) PTri(px, N, cx + i * 11 - 8, 146, cx + i * 11 + 8, 146, cx + i * 12, 166 - Mathf.Abs(i) * 3, p.hair); break;
            case 1: E(cx, 148, 44, 18, p.hair); E(cx - 38, 112, 14, 26, p.hair); E(cx + 38, 112, 14, 26, p.hair); break;
            case 3: E(cx, 148, 42, 16, p.hair); for (int i = -3; i <= 3; i++) E(cx + i * 12, 156 + (i % 2) * 4, 9, 9, p.hair); E(cx - 22, 134, 16, 6, p.hair); break;
            case 4: E(cx, 146, 42, 16, p.hair); E(cx + 6, 154, 38, 10, p.hair * 1.1f); break;
            case 5: for (int i = -2; i <= 2; i++) PTri(px, N, cx + i * 9 - 7, 140, cx + i * 9 + 7, 140, cx + i * 9, 178 - Mathf.Abs(i) * 5, p.hair); break;
            case 6: E(cx, 146, 41, 16, p.hair); break;
        }
        if (p.hat)
        {
            Color h = new Color(0.45f, 0.25f, 0.1f);
            E(cx, 140, 70, 13, h); E(cx, 152, 42, 24, h);
            for (int i = -2; i <= 2; i++) E(cx + i * 14, 140, 4, 4, new Color(0.85f, 0.7f, 0.3f));
        }
        if (p.cowboy)
        {
            Color h = new Color(0.85f, 0.75f, 0.55f);
            E(cx, 140, 72, 10, h); E(cx, 154, 40, 22, h); PRect(px, N, cx - 40, 142, cx + 40, 147, new Color(0.4f, 0.2f, 0.1f));
        }
        if (p.headphones)
        {
            Color h = new Color(0.12f, 0.12f, 0.15f);
            PRing(px, N, cx, 112, 50, 6, h, 112);
            E(cx - 44, 104, 11, 17, new Color(0.9f, 0.2f, 0.7f)); E(cx + 44, 104, 11, 17, new Color(0.9f, 0.2f, 0.7f));
        }
        if (bust)
        {
            // contorno escuro em volta (destaca o personagem do cenário)
            var outPx = (Color[])px.Clone();
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    if (px[y * N + x].a > 0.5f) continue;
                    float m = 0f;
                    for (int dy = -2; dy <= 2; dy++)
                        for (int dx = -2; dx <= 2; dx++)
                        {
                            int xx = x + dx, yy = y + dy;
                            if (xx < 0 || yy < 0 || xx >= N || yy >= N) continue;
                            m = Mathf.Max(m, px[yy * N + xx].a);
                        }
                    if (m > 0.5f) { Color o = px[y * N + x]; float a = Mathf.Max(o.a, 0.85f); outPx[y * N + x] = new Color(0.03f, 0.02f, 0.05f, a); }
                }
            px = outPx;
        }
        pClip = true;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        tex.SetPixels(px);
        tex.Apply();
        portraitCache[key] = tex;
        return tex;
    }

    static void PBlend(Color[] px, int i, Color c, float a)
    {
        if (a <= 0f) return;
        Color o = px[i];
        float na = a + o.a * (1f - a);
        px[i] = new Color(c.r * a + o.r * (1f - a), c.g * a + o.g * (1f - a), c.b * a + o.b * (1f - a), na);
    }

    static void PEllipse(Color[] px, int N, float cx, float cy, float rx, float ry, Color c)
    {
        int x0 = Mathf.Max(0, (int)(cx - rx - 2)), x1 = Mathf.Min(N - 1, (int)(cx + rx + 2));
        int y0 = Mathf.Max(0, (int)(cy - ry - 2)), y1 = Mathf.Min(N - 1, (int)(cy + ry + 2));
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float dx = (x + 0.5f - cx) / rx, dy = (y + 0.5f - cy) / ry;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01((1f - d) * Mathf.Min(rx, ry) + 0.5f);
                // só desenha dentro do círculo do retrato
                float ox = (x - N / 2f) / (N / 2f), oy = (y - N / 2f) / (N / 2f);
                if (pClip) a *= Mathf.Clamp01((0.98f - Mathf.Sqrt(ox * ox + oy * oy)) * N / 2f);
                PBlend(px, y * N + x, c, a);
            }
    }

    static void PRing(Color[] px, int N, float cx, float cy, float r, float th, Color c, float minY = -1f)
    {
        int x0 = Mathf.Max(0, (int)(cx - r - th - 2)), x1 = Mathf.Min(N - 1, (int)(cx + r + th + 2));
        int y0 = Mathf.Max(0, (int)(cy - r - th - 2)), y1 = Mathf.Min(N - 1, (int)(cy + r + th + 2));
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                if (y < minY) continue;
                float d = Mathf.Abs(Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy)) - r);
                PBlend(px, y * N + x, c, Mathf.Clamp01(th / 2f - d + 0.5f));
            }
    }

    static void PRect(Color[] px, int N, float xa, float ya, float xb, float yb, Color c)
    {
        for (int y = Mathf.Max(0, (int)ya); y < Mathf.Min(N, (int)Mathf.Ceil(yb)); y++)
            for (int x = Mathf.Max(0, (int)xa); x < Mathf.Min(N, (int)Mathf.Ceil(xb)); x++)
                PBlend(px, y * N + x, c, 1f);
    }

    static void PTri(Color[] px, int N, float ax, float ay, float bx, float by, float qx, float qy, Color c)
    {
        int x0 = Mathf.Max(0, (int)Mathf.Min(ax, Mathf.Min(bx, qx))), x1 = Mathf.Min(N - 1, (int)Mathf.Max(ax, Mathf.Max(bx, qx)) + 1);
        int y0 = Mathf.Max(0, (int)Mathf.Min(ay, Mathf.Min(by, qy))), y1 = Mathf.Min(N - 1, (int)Mathf.Max(ay, Mathf.Max(by, qy)) + 1);
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float X = x + 0.5f, Y = y + 0.5f;
                float d1 = (X - bx) * (ay - by) - (ax - bx) * (Y - by);
                float d2 = (X - qx) * (by - qy) - (bx - qx) * (Y - qy);
                float d3 = (X - ax) * (qy - ay) - (qx - ax) * (Y - ay);
                bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
                if (!(neg && pos)) PBlend(px, y * N + x, c, 1f);
            }
    }

    // ---------- durante o show: caixinha da meta ----------
    void DrawCareerGoalHud(float u, int liveScore)
    {
        if (!careerMode || careerSel < 0 || careerSel >= Career.Length) return;
        CareerShow s = Career[careerSel];
        float tw = 320 * u;
        Rect box = new Rect(Screen.width - tw - 30 * u, 96 * u, tw, 92 * u);
        Color gold = new Color(1f, 0.84f, 0f);
        Panel(new Rect(box.x - 3 * u, box.y - 3 * u, box.width + 6 * u, box.height + 6 * u), new Color(gold.r, gold.g, gold.b, 0.55f));
        Panel(box, new Color(0.04f, 0.04f, 0.08f, 0.85f));
        int judged = notesHit + misses;
        float pct = judged > 0 ? notesHit * 100f / judged : 100f;
        string status; float frac; bool ok;
        switch (s.goal)
        {
            case GoalStars:
                {
                    int proj = pct >= 95 ? 5 : pct >= 85 ? 4 : pct >= 70 ? 3 : pct >= 50 ? 2 : 1;
                    status = "Ritmo de " + proj + (proj > 1 ? " estrelas" : " estrela") + " (meta " + s.value.ToString("0") + ")"; frac = proj / 5f; ok = proj >= s.value; break;
                }
            case GoalStreak: status = $"Maior sequência: {bestStreak}/{s.value:0}"; frac = bestStreak / s.value; ok = bestStreak >= s.value; break;
            case GoalAccuracy: status = $"Acertos: {pct:0}% (meta {s.value:0}%)"; frac = pct / 100f; ok = pct >= s.value; break;
            case GoalRival:
                {
                    int rv = RivalScore(s);
                    status = $"Os Plugados: {rv:N0}"; frac = rv > 0 ? liveScore / (float)rv : 1f; ok = liveScore > rv; break;
                }
            case GoalNoRed: ok = minRock >= s.value; status = ok ? "Público aceso: OK" : "O público esfriou!"; frac = rock; break;
            default: status = $"Poder Estelar: {phrasesDone}/{s.value:0}"; frac = phrasesDone / s.value; ok = phrasesDone >= s.value; break;
        }
        Shadowed(new Rect(box.x + 16 * u, box.y + 4 * u, tw - 32 * u, 26 * u), "META  •  " + GoalText(s), Style(13, FontStyle.Bold, TextAnchor.MiddleLeft, u), gold);
        Shadowed(new Rect(box.x + 16 * u, box.y + 30 * u, tw - 32 * u, 30 * u), status, Style(18, FontStyle.Bold, TextAnchor.MiddleLeft, u), ok ? new Color(0.4f, 1f, 0.5f) : Color.white);
        Rect bar = new Rect(box.x + 16 * u, box.y + 66 * u, tw - 32 * u, 12 * u);
        Box(bar, new Color(0.15f, 0.15f, 0.2f));
        Box(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(frac), bar.height), ok ? new Color(0.3f, 0.9f, 0.4f) : gold);
    }

    // ---------- resultado: faixa da meta em cima do painel ----------
    void DrawCareerResultBanner(Rect panel, float u)
    {
        if (!careerEvaluated) return;
        CareerShow s = Career[careerSel];
        float k = Time.time - finishTime;
        float a = Mathf.Clamp01((k - 0.4f) * 3f);
        Rect b = new Rect(panel.x + 40 * u, Mathf.Max(6 * u, panel.y - 92 * u), panel.width - 80 * u, 80 * u);
        Color c = careerGoalMet ? new Color(0.1f, 0.55f, 0.25f) : new Color(0.6f, 0.15f, 0.15f);
        Panel(b, new Color(c.r, c.g, c.b, 0.95f * a));
        string head = careerGoalMet ? "META CUMPRIDA!" : "META NÃO CUMPRIDA";
        string detail = GoalText(s) + (s.goal == GoalRival ? $"  (Os Plugados: {careerRivalScore:N0})" : "");
        Shadowed(new Rect(b.x + 24 * u, b.y + 4 * u, b.width * 0.6f, 40 * u), head, Style(30, FontStyle.Bold, TextAnchor.MiddleLeft, u), new Color(1, 1, 1, a));
        Shadowed(new Rect(b.x + 24 * u, b.y + 42 * u, b.width * 0.7f, 30 * u), detail, Style(17, FontStyle.Normal, TextAnchor.MiddleLeft, u), new Color(1, 1, 1, 0.85f * a));
        string fans = careerFansGained > 0 ? $"+{careerFansGained:N0} fãs" : (careerGoalMet ? "" : "tente de novo!");
        Shadowed(new Rect(b.x, b.y, b.width - 24 * u, b.height), fans, Style(30, FontStyle.Bold, TextAnchor.MiddleRight, u), new Color(1f, 0.9f, 0.4f, a));
    }

    // =================================================================
    //  ficha cultural (antes da música começar)
    // =================================================================
    void DrawFicha(float u)
    {
        float ft = Time.time - fichaStart;
        float ex = fichaExiting ? Mathf.Clamp01((Time.time - fichaExitStart) / 0.45f) : 0f;

        // 0,0s: escurece
        Box(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.6f * Mathf.Clamp01(ft / 0.3f) * (1f - ex)));
        Color rc = fichaRegion >= 0 ? RegionColors[fichaRegion] : new Color(1f, 0.84f, 0f);
        SongMeta sm = selectedSong >= 0 && selectedSong < metas.Count ? metas[selectedSong] : new SongMeta { name = songName, artist = songArtist };

        // painel sobe de baixo; na saída, vai embora pra cima
        float pw = Mathf.Min(1400 * u, Screen.width - 80 * u), ph = 780 * u;
        float oy = (1f - EaseOut((ft - 0.05f) / 0.35f)) * Screen.height * 0.7f - ex * ex * Screen.height * 1.1f;
        Rect panel = new Rect((Screen.width - pw) / 2f, (Screen.height - ph) / 2f + oy, pw, ph);
        Panel(new Rect(panel.x - 4 * u, panel.y - 4 * u, panel.width + 8 * u, panel.height + 8 * u), rc);
        Panel(panel, new Color(0.05f, 0.05f, 0.09f, 0.97f));

        // 0,3s: capa entra girando e crescendo
        float art = 380 * u;
        Rect artRect = new Rect(panel.x + 50 * u, panel.y + 60 * u, art, art);
        float pa = Mathf.Clamp01((ft - 0.3f) / 0.5f);
        if (pa > 0f && albumArt != null)
        {
            float sc = Mathf.LerpUnclamped(0.2f, 1f, EaseOutBack(pa)) * (1f + beatPulse * 0.015f);
            Rect ar = new Rect(artRect.center.x - art * sc / 2f, artRect.center.y - art * sc / 2f, art * sc, art * sc);
            Matrix4x4 old = GUI.matrix;
            GUIUtility.RotateAroundPivot(-300f * (1f - pa) * (1f - pa), artRect.center);
            Box(new Rect(ar.x + 8 * u, ar.y + 10 * u, ar.width, ar.height), new Color(0, 0, 0, 0.5f));
            GUI.DrawTexture(ar, albumArt);
            GUI.matrix = old;
        }

        // 1,0s: etiqueta da região desliza da esquerda
        if (fichaRegion >= 0)
        {
            float pr = EaseOut((ft - 1.0f) / 0.3f);
            if (pr > 0f)
            {
                Rect pill = new Rect(artRect.x - (1f - pr) * (art + 120 * u), artRect.yMax + 24 * u, art, 46 * u);
                Panel(pill, rc);
                Shadowed(pill, "REGIÃO " + RegionNames[fichaRegion].ToUpper(), Style(24, FontStyle.Bold, TextAnchor.MiddleCenter, u), Color.white);
            }
        }
        float da = Mathf.Clamp01((ft - 1.1f) / 0.3f);
        Shadowed(new Rect(artRect.x, artRect.yMax + 78 * u, art, 30 * u), "Dificuldade: " + DiffNames[(int)difficulty],
                 Style(20, FontStyle.Normal, TextAnchor.MiddleCenter, u), new Color(0.8f, 0.8f, 0.85f, da));

        // 1,1s: mapinha do Brasil acendendo só a região da música
        if (fichaRegion >= 0 && regionTex[fichaRegion] != null)
        {
            float mp = Mathf.Clamp01((ft - 1.1f) / 0.4f);
            float ms = Mathf.Min(190 * u, panel.yMax - (artRect.yMax + 120 * u) - 20 * u);
            Rect m = new Rect(artRect.center.x - ms / 2f, artRect.yMax + 118 * u, ms, ms);
            if (mapShadow != null) Tex(new Rect(m.x + 4 * u, m.y + 6 * u, ms, ms), mapShadow, new Color(0, 0, 0, 0.7f * mp));
            Color gray = new Color(0.28f, 0.28f, 0.34f, mp);
            for (int r = 0; r < 5; r++)
            {
                if (regionTex[r] == null) continue;
                Color c = gray;
                if (r == fichaRegion)
                {
                    c = Color.Lerp(gray, Color.Lerp(rc, Color.white, 0.25f * beatPulse), mp);
                    c.a = mp;
                }
                Tex(m, regionTex[r], c);
            }
        }

        // 0,6s: nome da música letra por letra, depois artista e ano
        float tx = artRect.xMax + 50 * u, tw = panel.xMax - 50 * u - tx;
        string name = sm.name ?? "";
        int chars = Mathf.Clamp((int)((ft - 0.6f) * 30f), 0, name.Length);
        if (chars > 0)
            Shadowed(new Rect(tx, panel.y + 50 * u, tw, 60 * u), name.Substring(0, chars), Style(46, FontStyle.Bold, TextAnchor.MiddleLeft, u), Color.white);
        float aa = Mathf.Clamp01((ft - 0.6f - name.Length / 30f) * 3f);
        Shadowed(new Rect(tx + (1f - aa) * 20 * u, panel.y + 108 * u, tw, 36 * u), sm.artist + (sm.year != "" ? "  •  " + sm.year : ""),
                 Style(26, FontStyle.Normal, TextAnchor.MiddleLeft, u), new Color(1f, 0.85f, 0.4f, aa));
        Box(new Rect(tx, panel.y + 156 * u, tw * EaseOut((ft - 0.9f) / 0.4f), 3 * u), new Color(rc.r, rc.g, rc.b, 0.8f));

        // 1,4s: Contexto, Tema e Curiosidade aparecem um depois do outro, subindo
        var body = Style(21, FontStyle.Normal, TextAnchor.UpperLeft, u);
        body.richText = true;
        string[] blocks = (fichaText ?? "").Replace("\r", "").Split(new[] { "\n\n" }, System.StringSplitOptions.RemoveEmptyEntries);
        float by = panel.y + 176 * u;
        for (int i = 0; i < blocks.Length; i++)
        {
            string txt = blocks[i].Trim();
            float h = body.CalcHeight(new GUIContent(txt), tw);
            float ba = Mathf.Clamp01((ft - 1.4f - i * 0.25f) / 0.3f);
            if (ba > 0f)
                Shadowed(new Rect(tx, by + (1f - EaseOut(ba)) * 30 * u, tw, h), txt, body, new Color(0.93f, 0.93f, 0.95f, ba));
            by += h + 14 * u;
        }

        // 2,0s: botão pulsando no ritmo da prévia
        float bp = Mathf.Clamp01((ft - 2.0f) / 0.35f);
        if (bp > 0f)
        {
            float pop = EaseOutBack(bp) + beatPulse * 0.05f;
            Rect btn0 = new Rect(tx, panel.yMax - 110 * u, Mathf.Min(520 * u, tw), 72 * u);
            Rect btn = new Rect(btn0.center.x - btn0.width * pop / 2f, btn0.center.y - btn0.height * pop / 2f, btn0.width * pop, btn0.height * pop);
            float glow = 0.75f + 0.25f * beatPulse;
            if (RoundButton(btn, "▶  TOCAR  [ENTER]", new Color(0f, 0.62f * glow, 0.24f), 30, u, Color.Lerp(new Color(1f, 0.84f, 0f), Color.white, beatPulse * 0.5f)))
                BeginFichaExit();
            Shadowed(new Rect(btn0.xMax + 30 * u, btn0.y, 300 * u, btn0.height), "ESC volta",
                     Style(20, FontStyle.Normal, TextAnchor.MiddleLeft, u), new Color(0.7f, 0.7f, 0.75f, bp));
        }
    }

    // =================================================================
    //  tela de resultado (depois da música)
    // =================================================================
    Texture2D StarTex()
    {
        const int S = 128;
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var pts = new Vector2[10];
        for (int k = 0; k < 10; k++)
        {
            float a = Mathf.PI / 2f + k * Mathf.PI / 5f, r = k % 2 == 0 ? 0.95f : 0.42f;
            pts[k] = new Vector2(0.5f + Mathf.Cos(a) * r * 0.5f, 0.5f + Mathf.Sin(a) * r * 0.5f);
        }
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                // 4 amostras por pixel pra borda suave
                int hits = 0;
                for (int sy = 0; sy < 2; sy++)
                    for (int sx = 0; sx < 2; sx++)
                        if (Inside(new Vector2((x + 0.25f + sx * 0.5f) / S, (y + 0.25f + sy * 0.5f) / S), pts)) hits++;
                tex.SetPixel(x, y, new Color(1, 1, 1, hits / 4f));
            }
        tex.Apply();
        return tex;
    }

    void DrawResults(float u)
    {
        if (starTex == null) starTex = StarTex();
        float k = Time.time - finishTime;                       // tempo desde o fim (pras animações)
        float pct = notesTotal > 0 ? notesHit * 100f / notesTotal : 0f;
        int stars = ResultStars();
        Color rc = fichaRegion >= 0 ? RegionColors[fichaRegion] : new Color(1f, 0.84f, 0f);
        Color gold = new Color(1f, 0.82f, 0.2f);

        Box(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, Mathf.Clamp01(k * 2f) * 0.5f));   // deixa ver a plateia comemorando

        // painel entra deslizando de baixo
        float pw = Mathf.Min(1360 * u, Screen.width - 60 * u), ph = 860 * u;
        float slide = (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k * 2.5f))) * 120 * u;
        Rect panel = new Rect((Screen.width - pw) / 2f, (Screen.height - ph) / 2f + slide, pw, ph);
        Panel(new Rect(panel.x - 4 * u, panel.y - 4 * u, panel.width + 8 * u, panel.height + 8 * u), failed ? new Color(0.8f, 0.2f, 0.2f) : rc);
        Panel(panel, new Color(0.05f, 0.05f, 0.09f, 0.97f));

        // título
        Shadowed(new Rect(panel.x, panel.y + 25 * u, pw, 70 * u), failed ? "VOCÊ FALHOU!" : "MÚSICA CONCLUÍDA!",
                 Style(54, FontStyle.Bold, TextAnchor.MiddleCenter, u), failed ? new Color(1f, 0.4f, 0.4f) : Color.white);

        // ---------- coluna da esquerda: capa e música ----------
        float lx = panel.x + 50 * u, art = 300 * u, top = panel.y + 120 * u;
        if (albumArt != null) GUI.DrawTexture(new Rect(lx, top, art, art), albumArt);
        Shadowed(new Rect(lx, top + art + 14 * u, art, 40 * u), songName, Style(26, FontStyle.Bold, TextAnchor.MiddleCenter, u), Color.white);
        Shadowed(new Rect(lx, top + art + 52 * u, art, 30 * u), songArtist, Style(20, FontStyle.Normal, TextAnchor.MiddleCenter, u), new Color(1f, 0.85f, 0.4f));
        Rect pill = new Rect(lx + 40 * u, top + art + 95 * u, art - 80 * u, 40 * u);
        Panel(pill, DiffColors[(int)difficulty]);
        Shadowed(pill, DiffNames[(int)difficulty], Style(20, FontStyle.Bold, TextAnchor.MiddleCenter, u), Color.white);

        // ---------- coluna da direita ----------
        float rx = lx + art + 60 * u, rw = panel.xMax - 50 * u - rx;

        // estrelas aparecendo uma por uma
        float ss = 86 * u, sgap = 18 * u, sx0 = rx + (rw - (5 * ss + 4 * sgap)) / 2f;
        for (int i = 0; i < 5; i++)
        {
            float appear = Mathf.Clamp01((k - 0.5f - i * 0.25f) * 5f);
            bool on = i < stars && appear > 0f;
            float pop = on ? 1f + (1f - appear) * 0.6f : 1f;
            Rect sr = new Rect(sx0 + i * (ss + sgap) + ss * (1 - pop) / 2f, top + ss * (1 - pop) / 2f, ss * pop, ss * pop);
            Tex(new Rect(sr.x + 3 * u, sr.y + 5 * u, sr.width, sr.height), starTex, new Color(0, 0, 0, 0.6f));
            Tex(sr, starTex, on ? gold : new Color(0.22f, 0.22f, 0.28f));
        }

        // pontos contando
        float countT = Mathf.Clamp01((k - 0.3f) / 1.5f);
        int shown = Mathf.RoundToInt(score * (1f - Mathf.Pow(1f - countT, 3f)));
        Shadowed(new Rect(rx, top + ss + 15 * u, rw, 80 * u), shown.ToString("N0") + " pontos",
                 Style(60, FontStyle.Bold, TextAnchor.MiddleCenter, u), Color.white);
        if (newRecord && countT >= 1f)
            Shadowed(new Rect(rx, top + ss + 90 * u, rw, 36 * u), "NOVO RECORDE!",
                     Style(26, FontStyle.Bold, TextAnchor.MiddleCenter, u), new Color(gold.r, gold.g, gold.b, 0.6f + 0.4f * Mathf.Sin(Time.time * 6f)));
        else if (bestBefore > 0)
            Shadowed(new Rect(rx, top + ss + 90 * u, rw, 36 * u), "Recorde: " + bestBefore.ToString("N0"),
                     Style(22, FontStyle.Normal, TextAnchor.MiddleCenter, u), new Color(0.75f, 0.75f, 0.8f));

        // barra de precisão (perfeitos / bons / erros)
        float by = top + ss + 140 * u, bh = 22 * u;
        int total = Mathf.Max(1, perfects + goods + misses);
        float grow = Mathf.Clamp01((k - 0.8f) * 1.5f);
        float wP = rw * perfects / total * grow, wG = rw * goods / total * grow, wM = rw * misses / total * grow;
        Panel(new Rect(rx, by, rw, bh), new Color(0.15f, 0.15f, 0.2f));
        Box(new Rect(rx, by, wP, bh), new Color(0.2f, 0.85f, 0.35f));
        Box(new Rect(rx + wP, by, wG, bh), new Color(1f, 0.8f, 0.2f));
        Box(new Rect(rx + wP + wG, by, wM, bh), new Color(0.9f, 0.25f, 0.25f));

        // quadro de estatísticas
        string[] labels = { "Perfeitos", "Bons", "Erros", "Precisão", "Maior sequência", "Notas acertadas", "Notas longas", "Poder Estelar" };
        string[] values =
        {
            perfects.ToString(), goods.ToString(), misses.ToString(), $"{pct:0}%",
            bestStreak.ToString(), $"{notesHit}/{notesTotal}",
            $"{sustainsDone}/{sustainsTotal}", $"{phrasesDone}/{phraseLeft.Count}"
        };
        Color[] colors =
        {
            new Color(0.2f, 0.85f, 0.35f), new Color(1f, 0.8f, 0.2f), new Color(0.95f, 0.3f, 0.3f), Color.white,
            Color.white, Color.white, Color.white, SPColor
        };
        float gy = by + bh + 26 * u, cw = (rw - 30 * u) / 4f, chh = 92 * u;
        for (int i = 0; i < labels.Length; i++)
        {
            int col = i % 4, row = i / 4;
            float appear = Mathf.Clamp01((k - 1.0f - i * 0.08f) * 4f);
            Rect c = new Rect(rx + col * (cw + 10 * u), gy + row * (chh + 12 * u) + (1 - appear) * 20 * u, cw, chh);
            Panel(c, new Color(0.1f, 0.1f, 0.16f, appear));
            Color vc = colors[i]; vc.a = appear;
            Shadowed(new Rect(c.x, c.y + 8 * u, c.width, 46 * u), values[i], Style(34, FontStyle.Bold, TextAnchor.MiddleCenter, u), vc);
            Shadowed(new Rect(c.x, c.y + 54 * u, c.width, 28 * u), labels[i], Style(17, FontStyle.Normal, TextAnchor.MiddleCenter, u), new Color(0.75f, 0.75f, 0.8f, appear));
        }

        // gráfico: como foi ao longo da música
        float gyy = gy + 2 * (chh + 12 * u) + 8 * u;
        float reveal = Mathf.Clamp01((k - 1.4f) * 0.7f);
        Shadowed(new Rect(rx, gyy, rw, 24 * u), "Desempenho ao longo da música", Style(16, FontStyle.Normal, TextAnchor.MiddleLeft, u), new Color(0.75f, 0.75f, 0.8f, Mathf.Clamp01((k - 1.2f) * 3f)));
        DrawPerformanceGraph(new Rect(rx, gyy + 26 * u, rw, panel.yMax - 112 * u - (gyy + 26 * u)), reveal, u);

        // botões
        float btnY = panel.yMax - 100 * u, bw2 = 300 * u;
        Rect again = new Rect(rx + rw / 2f - bw2 - 10 * u, btnY, bw2, 66 * u);
        Rect back = new Rect(rx + rw / 2f + 10 * u, btnY, bw2, 66 * u);
        if (RoundButton(again, "JOGAR DE NOVO  [R]", new Color(0f, 0.6f, 0.24f), 22, u, careerEvaluated ? (Color?)null : new Color(1f, 0.84f, 0f))) ReloadScene();
        if (careerEvaluated)
        {
            if (RoundButton(back, "CONTINUAR  [ENTER]", new Color(0.75f, 0.45f, 0.05f), 22, u, new Color(1f, 0.84f, 0f))) CareerContinue();
        }
        else if (songs.Count > 0 && RoundButton(back, "MAPA  [ESC]", new Color(0.2f, 0.3f, 0.6f), 22, u)) BackToMenu();
        DrawCareerResultBanner(panel, u);
    }

    // =================================================================
    //  HUD
    // =================================================================
    // texto com sombra. Todos os estados (normal/hover/active) recebem a mesma cor:
    // antes o "hover" do Unity trocava a cor da sombra e o texto parecia duplicado.
    void Shadowed(Rect r, string text, GUIStyle s, Color color)
    {
        SetTextColor(s, new Color(0, 0, 0, 0.8f * color.a));
        GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), text, s);
        SetTextColor(s, color);
        GUI.Label(r, text, s);
    }

    static void SetTextColor(GUIStyle s, Color c)
    {
        s.normal.textColor = c; s.hover.textColor = c; s.active.textColor = c; s.focused.textColor = c;
        s.onNormal.textColor = c; s.onHover.textColor = c; s.onActive.textColor = c; s.onFocused.textColor = c;
    }

    // painel com cantos arredondados (textura gerada + 9-slice)
    GUIStyle panelStyle;
    void Panel(Rect r, Color c)
    {
        if (Event.current.type != EventType.Repaint) return;
        if (panelStyle == null)
        {
            const int S = 64, R = 22;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Max(R - x - 0.5f, x + 0.5f - (S - R))), dy = Mathf.Max(0f, Mathf.Max(R - y - 0.5f, y + 0.5f - (S - R)));
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(R - d + 0.5f)));
                }
            tex.Apply();
            panelStyle = new GUIStyle { border = new RectOffset(R, R, R, R) };
            panelStyle.normal.background = tex;
        }
        Color old = GUI.color;
        GUI.color = c;
        panelStyle.Draw(r, false, false, false, false);
        GUI.color = old;
    }

    // botão arredondado (sem estados do Unity, a gente controla o hover)
    bool RoundButton(Rect r, string label, Color baseColor, int fontSize, float u, Color? border = null)
    {
        bool hover = r.Contains(Event.current.mousePosition);
        if (border.HasValue) Panel(new Rect(r.x - 4 * u, r.y - 4 * u, r.width + 8 * u, r.height + 8 * u), border.Value);
        Panel(new Rect(r.x, r.y + 5 * u, r.width, r.height), baseColor * 0.45f + new Color(0, 0, 0, 1)); // "espessura"
        Panel(hover ? new Rect(r.x, r.y - 2 * u, r.width, r.height) : r, hover ? Color.Lerp(baseColor, Color.white, 0.2f) : baseColor);
        Shadowed(hover ? new Rect(r.x, r.y - 2 * u, r.width, r.height) : r, label, Style(fontSize, FontStyle.Bold, TextAnchor.MiddleCenter, u), Color.white);
        return GUI.Button(r, GUIContent.none, GUIStyle.none);
    }

    void Box(Rect r, Color c)
    {
        Color old = GUI.color;
        GUI.color = c;
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = old;
    }

    void Tex(Rect r, Texture t, Color c)
    {
        Color old = GUI.color;
        GUI.color = c;
        GUI.DrawTexture(r, t);
        GUI.color = old;
    }

    Font uiFont;
    bool fontTried;

    // diagnóstico: quais controles a Unity está vendo e o que está apertado
    void DrawInputDebug(float u)
    {
        string txt;
#if ENABLE_INPUT_SYSTEM
        var gp = Gamepad.current;
        var sb = new System.Text.StringBuilder("Input System (novo)\n");
        int count = 0;
        foreach (var d in InputSystem.devices)
            if (!(d is Keyboard) && !(d is Mouse)) { sb.Append("• ").Append(d.displayName).Append('\n'); count++; }
        if (count == 0) sb.Append("Nenhum controle detectado\n");
        if (gp != null)
        {
            sb.Append("Controle ativo: ").Append(gp.displayName).Append("\nApertado: ");
            string[] n = { "VERDE", "VERMELHO", "AMARELO", "AZUL", "LARANJA" };
            for (int i = 0; i < 5; i++) if (GuitarHeld(i)) sb.Append(n[i]).Append(' ');
            if (gp.dpad.up.isPressed || gp.dpad.down.isPressed) sb.Append("PALHETA ");
            if (gp.selectButton.isPressed) sb.Append("SELECT ");
        }
        txt = sb.ToString();
#else
        var names = Input.GetJoystickNames();
        txt = "Input Manager (antigo)\n" + (names.Length == 0 ? "Nenhum controle detectado" : string.Join("\n", names));
        for (int i = 0; i < 5; i++) if (GuitarHeld(i)) txt += "\nTraste " + (i + 1) + " apertado";
#endif
        var st = Style(16, FontStyle.Normal, TextAnchor.UpperLeft, u);
        Rect r = new Rect(10 * u, Screen.height - 150 * u, 520 * u, 140 * u);
        Box(r, new Color(0, 0, 0, 0.6f));
        Shadowed(new Rect(r.x + 8 * u, r.y + 6 * u, r.width - 16 * u, r.height - 12 * u), txt, st, new Color(0.6f, 1f, 0.6f));
    }

    // =================================================================
    //  som de erro (gerado por código, não precisa de arquivo)
    // =================================================================
    AudioSource sfx;
    AudioClip missClip;
    float lastMissSound = -1f;

    AudioClip MakeMissClip()
    {
        // "clanc" de guitarra abafada: duas ondas desafinadas + chiado, com o tom caindo
        int rate = 44100, n = (int)(rate * 0.32f);
        var data = new float[n];
        var rng = new System.Random(7);
        float lp = 0f, p1 = 0f, p2 = 0f, p3 = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            float env = Mathf.Exp(-t * 13f) * Mathf.Clamp01(t * 400f);
            float f = 110f * (1f - 0.3f * t);
            p1 = (p1 + f / rate) % 1f; p2 = (p2 + f * 1.06f / rate) % 1f; p3 = (p3 + f * 0.5f / rate) % 1f;
            float wave = (p1 * 2f - 1f) + (p2 * 2f - 1f) + 0.6f * (p3 < 0.5f ? 1f : -1f);
            float noise = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 40f);
            lp += (wave * 0.35f + noise * 0.6f - lp) * 0.18f;   // filtro pra ficar abafado
            data[i] = Mathf.Clamp(lp * env * 1.4f, -1f, 1f);
        }
        AudioClip clip = AudioClip.Create("Erro", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    void PlayMiss()
    {
        if (!missSound || missVolume <= 0f || sfx == null || missClip == null) return;
        if (Time.unscaledTime - lastMissSound < 0.07f) return;   // acorde errado não toca 3 vezes junto
        lastMissSound = Time.unscaledTime;
        sfx.pitch = Random.Range(0.92f, 1.08f);
        sfx.PlayOneShot(missClip, missVolume);
    }

    // =================================================================
    //  configurações salvas (volume, sincronia e teclas)
    // =================================================================
    float musicVolume = 1f;

    void LoadSettings()
    {
        musicVolume = PlayerPrefs.GetFloat("volMusica", 1f);
        missVolume = PlayerPrefs.GetFloat("volErro", missVolume);
        if (PlayerPrefs.HasKey("sincronia")) audioOffset = PlayerPrefs.GetFloat("sincronia", audioOffset);
        for (int i = 0; i < laneKeys.Length && i < 5; i++)
            if (PlayerPrefs.HasKey("tecla" + i)) laneKeys[i] = (KeyT)PlayerPrefs.GetInt("tecla" + i, 0);
        if (PlayerPrefs.HasKey("teclaSP")) starPowerKey = (KeyT)PlayerPrefs.GetInt("teclaSP", 0);
    }

    void SaveSettings()
    {
        PlayerPrefs.SetFloat("volMusica", musicVolume);
        PlayerPrefs.SetFloat("volErro", missVolume);
        PlayerPrefs.SetFloat("sincronia", audioOffset);
        for (int i = 0; i < laneKeys.Length && i < 5; i++) PlayerPrefs.SetInt("tecla" + i, (int)laneKeys[i]);
        PlayerPrefs.SetInt("teclaSP", (int)starPowerKey);
        PlayerPrefs.Save();
    }

    // nome da tecla pra mostrar na tela
    static string KeyName(KeyT k)
    {
        string n = k.ToString();
        switch (n)
        {
            case "None": return "-";
            case "Space": return "ESPAÇO";
            case "Enter": case "Return": return "ENTER";
            case "NumpadEnter": case "KeypadEnter": return "ENTER (NUM)";
            case "UpArrow": return "SETA CIMA";
            case "DownArrow": return "SETA BAIXO";
            case "LeftArrow": return "SETA ESQ";
            case "RightArrow": return "SETA DIR";
            case "LeftShift": return "SHIFT ESQ";
            case "RightShift": return "SHIFT DIR";
            case "LeftCtrl": case "LeftControl": return "CTRL ESQ";
            case "RightCtrl": case "RightControl": return "CTRL DIR";
            case "LeftAlt": return "ALT";
            case "RightAlt": case "AltGr": return "ALT GR";
            case "Backspace": return "BACKSPACE";
            case "Tab": return "TAB";
            case "CapsLock": return "CAPS LOCK";
        }
#if ENABLE_INPUT_SYSTEM
        // mostra a letra do teclado do jogador (ex.: Ç no teclado brasileiro)
        if (Keyboard.current != null)
        {
            try
            {
                var kc = Keyboard.current[k];
                if (kc != null && !string.IsNullOrEmpty(kc.displayName) && kc.displayName.Length <= 3) return kc.displayName.ToUpperInvariant();
            }
            catch (System.Exception) { }
        }
        if (n.StartsWith("Digit")) return n.Substring(5);
        if (n.StartsWith("Numpad")) return "NUM " + n.Substring(6);
#else
        if (n.StartsWith("Alpha")) return n.Substring(5);
        if (n.StartsWith("Keypad")) return "NUM " + n.Substring(6);
#endif
        return n.ToUpperInvariant();
    }

    // =================================================================
    //  pausa (ESC no meio da música)
    // =================================================================
    bool paused;
    int pauseCursor;
    float resumeCountdown;
    double pauseRealStart;
    static readonly string[] PauseItems = { "CONTINUAR", "REINICIAR MÚSICA", "VOLUME DA MÚSICA", "SOM DE ERRO", "SINCRONIA", "MUDAR TECLAS", "VOLTAR AO MAPA" };
    static bool IsValueItem(int i) => i >= 2 && i <= 4;

#if ENABLE_INPUT_SYSTEM
    bool GpPause() { var gp = Gamepad.current; return useGuitar && gp != null && gp.startButton.wasPressedThisFrame; }
#else
    bool GpPause() => useGuitar && Input.GetKeyDown(KeyCode.JoystickButton7);
#endif

    void Pause()
    {
        paused = true;
        pauseCursor = 0;
        resumeCountdown = 0f;
        if (music != null) music.Pause();
        pauseRealStart = Time.realtimeSinceStartupAsDouble;
        Time.timeScale = 0f;   // congela palco, partículas e animações
    }

    void StartResume() => resumeCountdown = 3f;   // 3, 2, 1 antes de voltar

    void Resume()
    {
        paused = false;
        resumeCountdown = 0f;
        Time.timeScale = 1f;
        if (music != null && music.clip != null)
        {
            if (clock < -0.05)
            {
                // pausou ainda na contagem inicial: agenda o começo da música de novo
                music.Stop();
                dspStart = AudioSettings.dspTime - clock;
                music.PlayScheduled(dspStart);
            }
            else music.UnPause();
        }
        realStart += Time.realtimeSinceStartupAsDouble - pauseRealStart;
    }

    void UpdatePause()
    {
        if (resumeCountdown > 0f)
        {
            resumeCountdown -= Time.unscaledDeltaTime;
            if (resumeCountdown <= 0f) Resume();
            return;
        }
        int n = PauseItems.Length;
        if (Pressed(kEsc) || GpPause() || GpBack()) { StartResume(); return; }
        if (Pressed(kDown) || GpDown()) pauseCursor = (pauseCursor + 1) % n;
        if (Pressed(kUp) || GpUp()) pauseCursor = (pauseCursor + n - 1) % n;
        if (Pressed(kLeft) || GpLeft()) AdjustPause(pauseCursor, -1);
        if (Pressed(kRight) || GpRight()) AdjustPause(pauseCursor, 1);
        if (Pressed(kEnter) || Pressed(kEnter2) || GpEnter()) ActivatePause(pauseCursor);
    }

    void AdjustPause(int i, int dir)
    {
        switch (i)
        {
            case 2:
                musicVolume = Mathf.Clamp01(Mathf.Round((musicVolume + dir * 0.1f) * 10f) / 10f);
                if (music != null) music.volume = musicVolume;
                break;
            case 3:
                missVolume = Mathf.Clamp01(Mathf.Round((missVolume + dir * 0.1f) * 10f) / 10f);
                lastMissSound = -1f; PlayMiss();   // toca pra ouvir como ficou
                break;
            case 4:
                audioOffset = Mathf.Round((audioOffset + dir * 0.01f) * 100f) / 100f;
                break;
            default: return;
        }
        SaveSettings();
    }

    void ActivatePause(int i)
    {
        switch (i)
        {
            case 0: StartResume(); break;
            case 1: ReloadScene(); break;
            case 5: OpenRebind(); break;
            case 6: Time.timeScale = 1f; BackToMenu(); break;
            default: AdjustPause(i, 1); break;
        }
    }

    string PauseValue(int i)
    {
        switch (i)
        {
            case 2: return Mathf.RoundToInt(musicVolume * 100) + "%";
            case 3: return missVolume <= 0f ? "DESLIGADO" : Mathf.RoundToInt(missVolume * 100) + "%";
            case 4: return $"{Mathf.RoundToInt(audioOffset * 1000):+0;-0;0} ms";
        }
        return "";
    }

    void DrawPause(float u)
    {
        if (resumeCountdown > 0f)
        {
            Box(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.25f));
            float f = resumeCountdown % 1f;
            var cs = Style(Mathf.RoundToInt(150 + 60 * f), FontStyle.Bold, TextAnchor.MiddleCenter, u);
            Shadowed(new Rect(0, Screen.height * 0.25f, Screen.width, 240 * u), Mathf.CeilToInt(resumeCountdown).ToString(), cs, Color.white);
            return;
        }

        Box(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.65f));
        int n = PauseItems.Length;
        float pw = 680 * u, rowH = 62 * u, gap = 12 * u;
        float ph = 160 * u + n * (rowH + gap) + 60 * u;
        Rect panel = new Rect((Screen.width - pw) / 2f, (Screen.height - ph) / 2f, pw, ph);
        Color rc = fichaRegion >= 0 ? RegionColors[fichaRegion] : new Color(1f, 0.84f, 0f);
        Panel(new Rect(panel.x - 4 * u, panel.y - 4 * u, pw + 8 * u, ph + 8 * u), rc);
        Panel(panel, new Color(0.05f, 0.05f, 0.09f, 0.97f));

        Shadowed(new Rect(panel.x, panel.y + 20 * u, pw, 70 * u), "PAUSADO", Style(56, FontStyle.Bold, TextAnchor.MiddleCenter, u), Color.white);
        string sub = songArtist != "" ? songName + "  —  " + songArtist : songName;
        Shadowed(new Rect(panel.x, panel.y + 88 * u, pw, 34 * u), sub, Style(22, FontStyle.Normal, TextAnchor.MiddleCenter, u), new Color(1f, 0.85f, 0.4f));

        Color gold = new Color(1f, 0.84f, 0f);
        for (int i = 0; i < n; i++)
        {
            Rect r = new Rect(panel.x + 40 * u, panel.y + 140 * u + i * (rowH + gap), pw - 80 * u, rowH);
            bool sel = i == pauseCursor;
            if (sel) Panel(new Rect(r.x - 3 * u, r.y - 3 * u, r.width + 6 * u, r.height + 6 * u), gold);
            Color bg = i == 6 ? new Color(0.35f, 0.12f, 0.12f) : i == 0 ? new Color(0f, 0.45f, 0.18f) : new Color(0.13f, 0.13f, 0.2f);
            Panel(r, sel ? Color.Lerp(bg, Color.white, 0.12f) : bg);

            if (IsValueItem(i))
            {
                Shadowed(new Rect(r.x + 22 * u, r.y, r.width, r.height), PauseItems[i], Style(22, FontStyle.Bold, TextAnchor.MiddleLeft, u), Color.white);
                float bs = 44 * u, vy = r.y + (rowH - bs) / 2f;
                Rect plus = new Rect(r.xMax - 14 * u - bs, vy, bs, bs);
                Rect minus = new Rect(plus.x - 170 * u, vy, bs, bs);
                if (RoundButton(minus, "-", new Color(0.25f, 0.25f, 0.35f), 28, u)) { pauseCursor = i; AdjustPause(i, -1); }
                if (RoundButton(plus, "+", new Color(0.25f, 0.25f, 0.35f), 28, u)) { pauseCursor = i; AdjustPause(i, 1); }
                Shadowed(new Rect(minus.xMax, r.y, plus.x - minus.xMax, r.height), PauseValue(i), Style(22, FontStyle.Bold, TextAnchor.MiddleCenter, u), gold);
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) pauseCursor = i;
            }
            else
            {
                Shadowed(r, PauseItems[i], Style(24, FontStyle.Bold, TextAnchor.MiddleCenter, u), Color.white);
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) { pauseCursor = i; ActivatePause(i); }
            }
        }
        Shadowed(new Rect(panel.x, panel.yMax - 50 * u, pw, 34 * u), "SETAS escolhem e ajustam   •   ENTER confirma   •   ESC continua",
                 Style(17, FontStyle.Normal, TextAnchor.MiddleCenter, u), new Color(0.75f, 0.75f, 0.8f));
    }

    // =================================================================
    //  trocar as teclas das notas
    // =================================================================
    bool rebinding, waitingKey;
    int bindCursor, waitingSince;
    static readonly string[] LaneNames = { "Verde", "Vermelho", "Amarelo", "Azul", "Laranja" };
#if ENABLE_INPUT_SYSTEM
    static readonly KeyT[] DefaultLaneKeys = { Key.A, Key.S, Key.D, Key.K, Key.L };
    const KeyT DefaultStarKey = Key.Space;
#else
    static readonly KeyT[] DefaultLaneKeys = { KeyCode.A, KeyCode.S, KeyCode.D, KeyCode.K, KeyCode.L };
    const KeyT DefaultStarKey = KeyCode.Space;
#endif
    int BindRows => Mathf.Min(laneKeys.Length, 5) + 3;   // notas + poder estelar + restaurar + voltar

    void OpenRebind() { rebinding = true; waitingKey = false; bindCursor = 0; }

    bool AnyKeyPressed(out KeyT key)
    {
        key = default(KeyT);
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current == null) return false;
        foreach (var kc in Keyboard.current.allKeys)
            if (kc != null && kc.wasPressedThisFrame) { key = kc.keyCode; return true; }
#else
        foreach (KeyCode k in System.Enum.GetValues(typeof(KeyCode)))
        {
            if ((int)k >= (int)KeyCode.Mouse0) continue;   // só teclado (sem mouse e controle)
            if (Input.GetKeyDown(k)) { key = k; return true; }
        }
#endif
        return false;
    }

    void UpdateRebind()
    {
        int lanes = Mathf.Min(laneKeys.Length, 5), n = BindRows;
        if (waitingKey)
        {
            if (Time.frameCount == waitingSince) return;
            if (Pressed(kEsc)) { waitingKey = false; return; }
            if (AnyKeyPressed(out KeyT k)) { AssignKey(bindCursor, k); waitingKey = false; }
            return;
        }
        if (Pressed(kEsc) || GpBack()) { rebinding = false; return; }
        if (Pressed(kDown) || GpDown()) bindCursor = (bindCursor + 1) % n;
        if (Pressed(kUp) || GpUp()) bindCursor = (bindCursor + n - 1) % n;
        if (Pressed(kEnter) || Pressed(kEnter2) || GpEnter()) ActivateRebind(bindCursor, lanes);
    }

    void ActivateRebind(int i, int lanes)
    {
        if (i <= lanes) { waitingKey = true; waitingSince = Time.frameCount; }   // nota ou poder estelar
        else if (i == lanes + 1)
        {
            for (int k = 0; k < lanes; k++) laneKeys[k] = DefaultLaneKeys[k];
            starPowerKey = DefaultStarKey;
            SaveSettings();
        }
        else rebinding = false;
    }

    // se a tecla já era de outra nota, as duas trocam de lugar
    void AssignKey(int row, KeyT k)
    {
        int lanes = Mathf.Min(laneKeys.Length, 5);
        KeyT old = row < lanes ? laneKeys[row] : starPowerKey;
        for (int i = 0; i < lanes; i++) if (i != row && laneKeys[i].Equals(k)) laneKeys[i] = old;
        if (row != lanes && starPowerKey.Equals(k)) starPowerKey = old;
        if (row < lanes) laneKeys[row] = k; else starPowerKey = k;
        SaveSettings();
    }

    void DrawRebind(float u)
    {
        int lanes = Mathf.Min(laneKeys.Length, 5), n = BindRows;
        Box(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.75f));
        float pw = 720 * u, rowH = 58 * u, gap = 10 * u;
        float ph = 170 * u + n * (rowH + gap) + 60 * u;
        Rect panel = new Rect((Screen.width - pw) / 2f, (Screen.height - ph) / 2f, pw, ph);
        Color gold = new Color(1f, 0.84f, 0f);
        Panel(new Rect(panel.x - 4 * u, panel.y - 4 * u, pw + 8 * u, ph + 8 * u), new Color(0.2f, 0.5f, 1f));
        Panel(panel, new Color(0.05f, 0.05f, 0.09f, 0.97f));
        Shadowed(new Rect(panel.x, panel.y + 20 * u, pw, 70 * u), "TECLAS", Style(54, FontStyle.Bold, TextAnchor.MiddleCenter, u), Color.white);
        Shadowed(new Rect(panel.x, panel.y + 90 * u, pw, 34 * u), "escolha a nota e aperte a tecla nova",
                 Style(21, FontStyle.Normal, TextAnchor.MiddleCenter, u), new Color(0.75f, 0.75f, 0.8f));

        for (int i = 0; i < n; i++)
        {
            Rect r = new Rect(panel.x + 40 * u, panel.y + 145 * u + i * (rowH + gap), pw - 80 * u, rowH);
            bool sel = i == bindCursor;
            if (sel) Panel(new Rect(r.x - 3 * u, r.y - 3 * u, r.width + 6 * u, r.height + 6 * u), gold);
            Color bg = i == n - 1 ? new Color(0.2f, 0.3f, 0.6f) : new Color(0.13f, 0.13f, 0.2f);
            Panel(r, sel ? Color.Lerp(bg, Color.white, 0.12f) : bg);

            if (i <= lanes)
            {
                Color dot = i < lanes ? laneColors[i] : SPColor;
                float ds = 34 * u;
                Rect dr = new Rect(r.x + 18 * u, r.y + (rowH - ds) / 2f, ds, ds);
                if (ringTex != null) Tex(dr, ringTex, dot); else Box(dr, dot);
                Shadowed(new Rect(dr.xMax + 16 * u, r.y, 300 * u, rowH), i < lanes ? LaneNames[i] : "Poder Estelar",
                         Style(23, FontStyle.Bold, TextAnchor.MiddleLeft, u), Color.white);

                Rect kr = new Rect(r.xMax - 250 * u, r.y + 8 * u, 236 * u, rowH - 16 * u);
                bool wait = waitingKey && sel;
                Panel(kr, wait ? new Color(0.5f, 0.4f, 0.05f) : new Color(0.04f, 0.04f, 0.07f));
                string txt = wait ? "aperte uma tecla..." : KeyName(i < lanes ? laneKeys[i] : starPowerKey);
                Color tc = wait ? new Color(1f, 1f, 1f, 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 8f)) : gold;
                Shadowed(kr, txt, Style(wait ? 18 : 22, FontStyle.Bold, TextAnchor.MiddleCenter, u), tc);
            }
            else
                Shadowed(r, i == lanes + 1 ? "RESTAURAR PADRÃO (A S D K L)" : "VOLTAR", Style(22, FontStyle.Bold, TextAnchor.MiddleCenter, u), Color.white);

            if (!waitingKey && GUI.Button(r, GUIContent.none, GUIStyle.none)) { bindCursor = i; ActivateRebind(i, lanes); }
        }
        Shadowed(new Rect(panel.x, panel.yMax - 50 * u, pw, 34 * u),
                 waitingKey ? "ESC cancela" : "ENTER troca a tecla   •   ESC volta",
                 Style(17, FontStyle.Normal, TextAnchor.MiddleCenter, u), new Color(0.75f, 0.75f, 0.8f));
    }

    void OnGUI()
    {
        DrawGUI();
        DrawWipe();
    }

    void DrawGUI()
    {
        if (showInputDebug) { float uu = Screen.height / 1080f; DrawInputDebug(uu); }
        if (!fontTried) { fontTried = true; uiFont = Resources.Load<Font>("UI/RussoOne-Regular"); }
        if (uiFont != null) GUI.skin.font = uiFont;
        float u = Screen.height / 1080f; // escala com a resolução
        GUIStyle big = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(54 * u), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight };
        GUIStyle mid = new GUIStyle(big) { fontSize = Mathf.RoundToInt(28 * u) };
        GUIStyle small = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(24 * u) };
        GUIStyle center = new GUIStyle(big) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(60 * u) };
        int liveScore = score + Mathf.RoundToInt(sustainScore);

        if (inMenu) { GUI.enabled = !rebinding; DrawMenu(u); GUI.enabled = true; if (rebinding) DrawRebind(u); return; }
        if (loadingScreen) { DrawLoading(u); return; }
        if (showingFicha) { DrawFicha(u); return; }

        if (finished && !recordMode) { DrawResults(u); return; }

        if (finished)
        {
            Box(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.75f));
            float pct = notesTotal > 0 ? notesHit * 100f / notesTotal : 0f;
            int stars = pct >= 95 ? 5 : pct >= 85 ? 4 : pct >= 70 ? 3 : pct >= 50 ? 2 : 1;
            string result = recordMode
                ? $"Gravação terminada: {recorded.Count} notas\n(veja o Console)"
                : (failed ? "VOCÊ FALHOU!" : "MÚSICA CONCLUÍDA!") +
                  $"\n{new string('★', stars)}{new string('☆', 5 - stars)}" +
                  $"\n\n{liveScore:N0} pontos\nNotas: {notesHit}/{notesTotal} ({pct:0}%)\nMaior sequência: {bestStreak}";
            center.fontSize = Mathf.RoundToInt(48 * u);
            Shadowed(new Rect(0, 0, Screen.width, Screen.height), result + (songs.Count > 0 ? "\n\n[R] jogar de novo     [ESC] menu" : "\n\n[R] jogar de novo"), center, Color.white);
            return;
        }

        float t = SongTime;

        // introdução: capa + nome da música
        if (t < 4f && (songName != "" || albumArt != null))
        {
            float a = Mathf.Clamp01(4f - t);
            float x = 40 * u, y = 40 * u;
            if (albumArt != null)
            {
                Tex(new Rect(x, y, 160 * u, 160 * u), albumArt, new Color(1, 1, 1, a));
                x += 180 * u;
            }
            var title = new GUIStyle(small) { fontSize = Mathf.RoundToInt(44 * u), fontStyle = FontStyle.Bold };
            Shadowed(new Rect(x, y, 900 * u, 60 * u), songName, title, new Color(1, 1, 1, a));
            Shadowed(new Rect(x, y + 60 * u, 900 * u, 40 * u), songArtist, small, new Color(1, 0.85f, 0.4f, a));
            if (songCharter != "") Shadowed(new Rect(x, y + 100 * u, 900 * u, 40 * u), "Chart: " + songCharter, small, new Color(0.8f, 0.8f, 0.8f, a));
        }

        // contagem 3, 2, 1 (cada número aparece grande e encolhe) e "VAI!"
        Color cdc = fichaRegion >= 0 ? Color.Lerp(Color.white, RegionColors[fichaRegion], 0.35f) : Color.white;
        if (t < 0)
        {
            float f = (-t) % 1f;
            var cdStyle = new GUIStyle(center) { fontSize = Mathf.RoundToInt(150 * u * (1f + 0.5f * f * f)) };
            cdc.a = Mathf.Clamp01(f * 4f);
            Shadowed(new Rect(0, Screen.height * 0.18f, Screen.width, 300 * u), Mathf.CeilToInt(-t).ToString(), cdStyle, cdc);
        }
        else if (t < 0.7f && startDelay > 0f)
        {
            var goStyle = new GUIStyle(center) { fontSize = Mathf.RoundToInt(130 * u * (1f + t * 0.6f)) };
            cdc.a = 1f - t / 0.7f;
            Shadowed(new Rect(0, Screen.height * 0.18f, Screen.width, 300 * u), "VAI!", goStyle, cdc);
        }

        if (recordMode)
        {
            Shadowed(new Rect(20, Screen.height - 80 * u, 800 * u, 60 * u), $"● GRAVANDO — {recorded.Count} notas", new GUIStyle(mid) { alignment = TextAnchor.MiddleLeft }, Color.red);
            DrawOverlays(u);
            return;
        }

        // tempo da música (canto superior direito): decorrido / total e quanto falta
        {
            float total = Mathf.Max(1f, songEnd);
            float elapsed = Mathf.Clamp(t, 0f, total);
            float tw = 320 * u, th = Mathf.Max(56 * u, 46f);
            Rect box = new Rect(Screen.width - tw - 30 * u, 24 * u, tw, th);
            Color tcol = fichaRegion >= 0 ? RegionColors[fichaRegion] : new Color(1f, 0.84f, 0f);
            Panel(new Rect(box.x - 3 * u, box.y - 3 * u, box.width + 6 * u, box.height + 6 * u), new Color(tcol.r, tcol.g, tcol.b, 0.6f));
            Panel(box, new Color(0.04f, 0.04f, 0.08f, 0.85f));
            Shadowed(new Rect(box.x + 18 * u, box.y, tw - 36 * u, th), $"{FormatTime(elapsed)} / {FormatTime(total)}",
                     Style(28, FontStyle.Bold, TextAnchor.MiddleLeft, u), Color.white);
            Shadowed(new Rect(box.x + 18 * u, box.y, tw - 36 * u, th), "faltam " + FormatTime(total - elapsed),
                     Style(18, FontStyle.Normal, TextAnchor.MiddleRight, u), new Color(1f, 0.85f, 0.4f));
        }

        DrawCareerGoalHud(u, liveScore);

        // nome da parte da música (Intro, Refrão...)
        if (sectionTimer > 0 && sectionName != "")
        {
            float a = Mathf.Clamp01(sectionTimer) * Mathf.Clamp01((2.5f - sectionTimer) * 4f);
            var sec = new GUIStyle(center) { fontSize = Mathf.RoundToInt(30 * u), fontStyle = FontStyle.Italic };
            Shadowed(new Rect(0, 30 * u, Screen.width, 50 * u), "— " + sectionName + " —", sec, new Color(1, 1, 1, a));
        }

        // ---------- painel esquerdo: pontos, multiplicador, sequência, poder estelar ----------
        float px = Screen.width * 0.5f - 870 * u, py = Screen.height - 380 * u;
        // HUD com o tema da região: placa de fundo com a cor e a estampa típica
        Color hc = fichaRegion >= 0 ? RegionColors[fichaRegion] : new Color(1f, 0.84f, 0f);
        Texture2D motif = MotifTex(fichaRegion);
        Rect plate = new Rect(px - 20 * u, py - 22 * u, 340 * u, 350 * u);
        Panel(new Rect(plate.x - 3 * u, plate.y - 3 * u, plate.width + 6 * u, plate.height + 6 * u), new Color(hc.r, hc.g, hc.b, 0.55f));
        Panel(plate, new Color(0.03f, 0.03f, 0.06f, 0.62f));
        if (motif != null)
        {
            Tex(new Rect(plate.x + 10 * u, plate.y + 8 * u, plate.width - 20 * u, 18 * u), motif, new Color(1, 1, 1, 0.85f));
            Tex(new Rect(plate.x + 10 * u, plate.yMax - 26 * u, plate.width - 20 * u, 18 * u), motif, new Color(1, 1, 1, 0.85f));
        }
        Shadowed(new Rect(px, py, 300 * u, 70 * u), liveScore.ToString("N0"), big, Color.white);

        // círculo do multiplicador
        Color mc = starActive ? SPColor : MultColor(BaseMultiplier);
        float cs = 120 * u, cx = px + 300 * u - cs, cy = py + 80 * u;
        float bump = 1f + beatPulse * 0.06f;
        Rect circle = new Rect(cx - cs * (bump - 1) / 2, cy - cs * (bump - 1) / 2, cs * bump, cs * bump);
        Tex(new Rect(circle.x - 6 * u, circle.y - 6 * u, circle.width + 12 * u, circle.height + 12 * u), ringTex, new Color(hc.r, hc.g, hc.b, 0.9f));   // aro na cor da região
        Tex(circle, ringTex, new Color(0.05f, 0.05f, 0.08f, 0.85f));
        Tex(new Rect(circle.x + 6 * u, circle.y + 6 * u, circle.width - 12 * u, circle.height - 12 * u), ringTex, new Color(mc.r, mc.g, mc.b, 0.9f));
        var multStyle = new GUIStyle(center) { fontSize = Mathf.RoundToInt(50 * u) };
        Shadowed(circle, "x" + Multiplier, multStyle, Color.white);

        // luzinhas do progresso até o próximo multiplicador
        int lit = BaseMultiplier >= 4 ? 10 : streak % 10;
        for (int i = 0; i < 10; i++)
            Box(new Rect(px + 300 * u - (10 - i) * 26 * u, py + 212 * u, 20 * u, 12 * u),
                i < lit ? mc : new Color(0.2f, 0.2f, 0.2f, 0.8f));

        Shadowed(new Rect(px, py + 230 * u, 300 * u, 40 * u), $"Sequência: {streak}", mid, new Color(0.9f, 0.9f, 0.9f));

        // barra do Poder Estelar (4 partes)
        float bw = 260 * u, bh = 16 * u, bx = px + 300 * u - bw, by = py + 280 * u;
        Box(new Rect(bx - 5 * u, by - 5 * u, bw + 10 * u, bh + 10 * u), new Color(hc.r, hc.g, hc.b, 0.7f));
        Box(new Rect(bx - 3 * u, by - 3 * u, bw + 6 * u, bh + 6 * u), new Color(0.05f, 0.05f, 0.08f, 0.9f));
        float glow = starActive ? 0.75f + 0.25f * Mathf.Sin(Time.time * 10f) : (starPower >= 0.5f ? 0.8f + 0.2f * Mathf.Sin(Time.time * 6f) : 0.7f);
        Box(new Rect(bx, by, bw * starPower, bh), new Color(SPColor.r, SPColor.g, SPColor.b, glow));
        for (int i = 1; i < 4; i++) Box(new Rect(bx + bw * i / 4f - 1.5f * u, by, 3 * u, bh), new Color(0, 0, 0, 0.8f));
        if (starPower >= 0.5f && !starActive)
            Shadowed(new Rect(px, by + 18 * u, 300 * u, 30 * u), KeyName(starPowerKey) + " = Poder Estelar", new GUIStyle(small) { alignment = TextAnchor.MiddleRight }, SPColor);

        // ---------- medidor de rock (direita) ----------
        float mx = Screen.width * 0.5f + 580 * u, my = Screen.height - 400 * u, mh = 300 * u, mw = 26 * u;
        Box(new Rect(mx - 6 * u, my - 6 * u, mw + 12 * u, mh + 12 * u), new Color(hc.r, hc.g, hc.b, 0.7f));
        if (motif != null) Tex(new Rect(mx - 6 * u, my + mh + 10 * u, mw + 12 * u, 12 * u), motif, Color.white);
        Box(new Rect(mx - 3 * u, my - 3 * u, mw + 6 * u, mh + 6 * u), new Color(0.1f, 0.1f, 0.1f, 0.9f));
        Box(new Rect(mx, my, mw, mh / 3f), new Color(0.1f, 0.6f, 0.1f, 0.5f));
        Box(new Rect(mx, my + mh / 3f, mw, mh / 3f), new Color(0.7f, 0.6f, 0.1f, 0.5f));
        Box(new Rect(mx, my + 2 * mh / 3f, mw, mh / 3f), new Color(0.7f, 0.1f, 0.1f, 0.5f));
        Color needle = rock > 0.66f ? Color.green : rock > 0.33f ? Color.yellow : Color.red;
        Box(new Rect(mx - 8 * u, my + (1f - rock) * mh - 4 * u, mw + 16 * u, 8 * u), needle);

        // ---------- avisos ----------
        if (popupTimer > 0)
        {
            float k = 1.6f - popupTimer;                                  // tempo desde que apareceu
            float scale = k < 0.15f ? Mathf.Lerp(1.6f, 1f, k / 0.15f) : 1f; // "pula" ao aparecer
            Color pc = popupColor; pc.a = Mathf.Clamp01(popupTimer * 2f);
            var ps = new GUIStyle(center) { fontSize = Mathf.RoundToInt(46 * u * scale) };
            Shadowed(new Rect(0, Screen.height * 0.2f, Screen.width, 80 * u), popup, ps, pc);
        }

        if (syncMsgTimer > 0)
            Shadowed(new Rect(0, 90 * u, Screen.width, 40 * u), $"Sincronia: {Mathf.RoundToInt(audioOffset * 1000):+0;-0;0} ms   (teclas - e +)",
                     new GUIStyle(center) { fontSize = Mathf.RoundToInt(26 * u) }, new Color(1f, 1f, 1f, Mathf.Clamp01(syncMsgTimer * 2f)));

        // "+pontos" das notas longas
        Camera camC = Camera.main;
        for (int i = floats.Count - 1; i >= 0; i--)
        {
            FloatText f = floats[i];
            f.time -= Time.deltaTime;
            if (f.time <= 0f) { floats.RemoveAt(i); continue; }
            if (camC == null) continue;
            Vector3 sp = camC.WorldToScreenPoint(new Vector3(LaneX(f.lane), 0.3f, 0f));
            float rise = (0.9f - f.time) * 120f * u;
            Color fc = f.color; fc.a = Mathf.Clamp01(f.time * 2f);
            var fs = new GUIStyle(center) { fontSize = Mathf.RoundToInt(30 * u) };
            Shadowed(new Rect(sp.x - 100 * u, Screen.height - sp.y - 80 * u - rise, 200 * u, 40 * u), f.text, fs, fc);
        }

        if (judgmentTimer > 0)
        {
            var j = new GUIStyle(center) { fontSize = Mathf.RoundToInt(34 * u) };
            Color jc = lastJudgment == "ERROU" ? new Color(1, 0.3f, 0.3f) : lastJudgment == "BOM" ? Color.white : new Color(1, 0.9f, 0.3f);
            jc.a = Mathf.Clamp01(judgmentTimer * 3f);
            Shadowed(new Rect(0, Screen.height * 0.42f, Screen.width, 60 * u), lastJudgment, j, jc);
        }
        DrawOverlays(u);
    }

    void DrawOverlays(float u)
    {
        if (rebinding) DrawRebind(u);
        else if (paused) DrawPause(u);
    }
}
