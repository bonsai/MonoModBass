# PRD: Moogライク・モジュラー・ベースシンセ（Windows Native）

| 項目 | 内容 |
| --- | --- |
| プロダクト仮称 | MonoMod Bass |
| 種別 | Windowsデスクトップ向けスタンドアロン・シンセサイザー（EXE） |
| バージョン | MVP / v0.1 |
| 対象ユーザー | PC上で太いアナログ風ベース音を演奏・制作したい個人クリエイター |
| 操作方針 | 演奏時に触る音色パラメータは4マクロのみ |
| 実装候補 | C# / .NET 8、WPF、WASAPI、WebSocket、JSON |

## 1. 背景と目的

Moogに着想を得た太い単音ベースを、モジュラー的に組み替えながら即座に鳴らせるWindowsネイティブ・アプリを作る。PC単体で演奏でき、ローカルで稼働するAI APIにコード進行／和音候補を依頼し、その結果をアルペジオやベースパターンへ反映する。

ソースコードと音色・パッチ・AI設定・コード進行データを分離し、利用者が再ビルドせずに音色や設定を編集できる構成とする。

音作りと和音選択は「ランダム提案からユーザーが確定していく」探索体験を中心にする。システムは候補を提示するだけで、現在の案を採用・固定・保存する最終決定は常にユーザーが行う。

## 2. 成功指標

- 起動から音が出るまで10秒以内（一般的なWindows PC、初回以外）。
- 48 kHz / 256 samples時に、発音操作から音声出力までの目標レイテンシー20 ms未満。
- プリセット保存・再読込で音色パラメータが100%再現される。
- 提案モードで候補を再生成しても、ユーザーが固定した項目は変更されない。
- ローカルAI停止中でも、シンセの演奏・保存・スマホ／PCブラウザ操作は継続できる。
- MIDIキーボードまたはPCキーボードで、単音ベースを即時演奏できる。

## 3. スコープ

### MVPに含める

- Windows 10/11 x64用の単体EXE（インストーラーまたは配布ZIP）。
- モノフォニック・シンセ音源：2 VCO、ミキサー、24 dB/octラダーフィルター風LPF、ADSR、LFO、ドライブ、マスター出力。
- 仮想パッチケーブルではなく、明示的なモジュレーション割当（Source / Destination / Amount）を最大8本。
- PCキーボード、MIDI Input、画面UIからの演奏・制御。
- JSONプリセット、JSONコード進行、JSON設定の読込・保存。
- localhostのOpenAI互換AI APIへ、コード進行／和音候補の生成を依頼する機能。
- 同一LAN上のスマホまたはPCブラウザから接続できる共通リモート操作画面。
- EXE内で完結するWPFネイティブUI。リモートUIが未接続でも全機能を操作できる。
- Webカメラを用いた簡易ジェスチャー制御（実験機能）。

### MVPに含めない

- ポリフォニックな音源、DAW向けVST3/AUプラグイン、録音・ミキシング機能。
- クラウドAI、アカウント、外部へのユーザー情報送信。
- 物理モジュラー機器とのCV/Gate入出力。
- スマホのネイティブアプリ配布（v1はスマホ／PCブラウザ共通のWeb UI）。
- カメラだけで行う高精度・低遅延な演奏入力。

## 4. ユーザーストーリー

1. ユーザーはアプリを起動し、プリセットを選んでPC/MIDIキーボードで太いベースを演奏できる。
2. ユーザーはネイティブUIの4マクロノブを動かし、音を即座に変えられる。
3. ユーザーはスマホまたは別PCのブラウザを開き、PCに表示された接続URLまたはQRコードから、同一のリモートUIで主要ノブと演奏パッドを操作できる。
4. ユーザーは「BPM 120、暗いテクノ、A minor」のような指示を入力し、ローカルAIからJSON形式のコード進行を得て、試聴・適用・保存できる。
5. ユーザーはカメラジェスチャーを有効にし、手の上下でフィルター、左右でLFO量を変化させられる。誤検出時にはワンクリックで停止できる。
6. ユーザーは「Suggest」を押してランダムな4マクロ値とコード進行候補を受け取り、気に入った要素を固定しながら次の候補を比較し、最後に「確定」してプリセットとして保存できる。

## 5. 機能要件

### 5.1 音源

- 発音はモノフォニック。最後に押したノート優先、レガートとグライドを設定可能にする。
- 内部音源は、2 VCO、ノイズ源、VCOミキサー、ラダーフィルター風LPF、Amp/Filter ENV、LFO、フィルター前ドライブで構成する。
- 波形、デチューン、エンベロープ、LFO波形、keyboard trackingなどの詳細値はプリセットJSONに保存し、MVPの演奏UIには表示しない。
- ユーザーがリアルタイムに操作できる音色パラメータは、次の4マクロだけとする。

| マクロ | 範囲 | 内部への割当 |
| --- | --- | --- |
| `Tone` | 0〜100 | Filter Cutoffを主に制御し、上限付近でFilter ENV Amountを少量加える |
| `Bite` | 0〜100 | Filter Resonanceと軽いFilter Driveを連動制御する |
| `Motion` | 0〜100 | LFO AmountとLFO Rateを連動制御し、主にFilter Cutoffへ送る |
| `Weight` | 0〜100 | VCO Mix、Sub Oscillator Level、Driveを連動制御して低域の太さを変える |

- 各マクロの変換カーブと可動範囲はプリセットJSONで定義できる。音量は安全のため設定画面でのみ変更可能とする。
- マクロ値はクリックノイズ防止のため平滑化し、音声コールバック内でファイルI/O、AI通信、UI処理をしない。
- オーディオはWASAPI共有モードを初期対応とし、デバイス・サンプルレート・バッファサイズを設定画面で選択可能にする。

### 5.2 モジュレーション

- モジュレーションルートは音源内部とプリセットJSONで管理し、MVPの演奏UIでは直接編集しない。
- Source: LFO 1、Filter ENV、Amp ENV、Velocity、Mod Wheel、Gesture X、Gesture Y。
- Destination: VCO1 Pitch、VCO2 Pitch、VCO Mix、Filter Cutoff、Resonance、Amp Gain、Drive、LFO Rate。
- 1ルートは source / destination / amount / enabled を持つ。プリセットあたりの上限は8ルート。
- 範囲外の値はDSP側で必ず安全な最小・最大値にクランプする。

### 5.3 コード進行・ローカルAI

- AI接続先は初期値 `http://127.0.0.1:11434/v1` のOpenAI互換Chat Completions APIとし、設定JSONで変更可能にする。
- AIへ渡す入力は、キー、スケール、BPM、拍子、長さ、小節数、ムード、複雑さ、任意の自然言語メモ。
- 応答はJSON Schema相当の検証を行う。検証失敗時は自動修復を最大1回試行し、それでも失敗すればユーザーにエラーを表示して既存データを保持する。
- AIの出力は chord progression（コード名、構成音、開始拍、長さ）として保存する。音を鳴らすために、各コードのルートまたは指定ルールでモノフォニック・ベースノートへ変換する。
- AI不在時用に、ダイアトニック進行を生成するローカルの規則ベース・フォールバックを提供する。
- APIキーを必要とする接続先を許容する場合、キーはJSONに保存せずWindows Credential Managerに保存する。

### 5.4 提案・確定フロー（中心機能）

- アプリは初回起動時とユーザー操作時に、現在のキー、スケール、BPM、ムード、4マクロ値を基に候補を生成する。
- 1回の提案では、音色マクロの候補を1案、コード進行を3案提示する。候補には再現用の `seed` を必ず記録する。
- 音色候補は、プリセットが定める安全範囲内で `Tone`、`Bite`、`Motion`、`Weight` を擬似乱数で生成する。音量や危険なDSP詳細パラメータはランダム変更しない。
- コード候補は、ローカルAIが利用可能ならAIに生成を依頼する。AI停止時は規則ベース生成器が、同じ `seed` から候補を生成する。
- ユーザーは各候補に対して「試聴」「採用」「再提案」「固定」を行える。`固定`したマクロ、キー、スケール、BPM、コード候補は次回提案時に変更しない。
- 「確定」操作を行うまでは、提案は作業中セッションにのみ存在する。「確定」時にだけ音色JSONとコード進行JSONを保存する。
- 確定済みの案を変更する場合は、新しい提案セッションとして扱い、既存の確定データを上書きしない。

提案状態の遷移:

```text
Draft → Suggesting → Previewing → (Fix item → Suggesting)* → Confirmed → Saved
                              └→ Discarded
```

### 5.5 操作UI

- ネイティブUI（WPF）はアプリの正式な主操作画面とし、Preset、Transport / BPM、4 Macro Knobs、Suggestion Tray、AI Chords、Input Statusの順に配置する。VCO、Filter、Envelope、LFO、Modulationの個別編集パネルは設けない。
- 4ノブはドラッグ、マウスホイール、数値入力に対応する。ほかに演奏、プリセット選択、BPM、AI指示の操作を置くが、音色マクロは増やさない。
- AIが提案したコード進行は、適用前にコード名・小節・ベースノート列を確認できる。
- Suggestion Trayには現在の音色案、コード進行3案、`試聴`、`採用`、`再提案`、`固定`、`確定して保存`を表示する。確定前の案には「未保存」と明示する。
- ネイティブUIとWeb UIは同一のControl Command QueueとState Snapshotを使う。どちらで変更しても、もう一方へ200 ms以内に状態を反映する。
- 危険な状態を避けるため、出力音量は初期値-12 dB、起動時はすべてのノートをOffにする。

### 5.6 共通リモートWeb UI（スマホ・PCブラウザ）

- PCアプリがローカルWebSocketサーバーと静的Web UIを起動する。
- スマホとPCブラウザは同一のレスポンシブWeb UIを利用する。狭い画面では縦1列、大画面ではノブ・候補・演奏パッドを並列表示する。
- 接続端末は同一LANからURLへアクセスする。スマホではQRコード、PCではURL入力または表示中のリンクを使う。認証用の使い捨てペアリングトークンをURLに含める。
- 操作対象は Note Pad、All Notes Off、`Tone`、`Bite`、`Motion`、`Weight`、Preset選択、BPM、現在の提案の試聴／採用／再提案／確定。
- Web UIはネイティブUIと同じ提案状態、プリセット名、接続状態を表示する。ブラウザだけでアプリを起動・終了したり、AI接続先・音声デバイス・詳細設定を変更したりはできない。
- サーバーはLAN内IPでのみ待受け、外部公開・ポート開放はしない。接続中の端末数はMVPで1台（スマホまたはPCのどちらか）。
- 接続断時は最後の値を維持し、ノート入力は150 ms以内に解除する。

### 5.7 カメラジェスチャー（実験機能）

- 実装は OpenCvSharp によるカメラ取得と、MediaPipe Hands互換の手ランドマーク推定を候補とする。
- MVPのジェスチャーは片手のみ：手首X→`Tone`、手首Y→`Motion`、握りこぶし→Hold、開いた手→解除。
- 手検出の信頼度が閾値未満のときは値を更新しない。操作値にはローパス平滑化とデッドゾーンを適用する。
- カメラ利用は明示的な開始操作を必須とし、停止後はキャプチャデバイスを解放する。映像・ランドマークは保存／送信しない。
- ジェスチャーは演奏ノートの直接トリガーには使わず、音色変化に限定する。

## 6. 操作方式の意思決定

| 方式 | 判定 | 理由 |
| --- | --- | --- |
| スマホWeb UI | MVP正式採用 | 触覚的で予測可能、実装・検証が容易、追加配布が不要 |
| カメラ + MediaPipe | 実験機能 | 表現力は高いが照明・CPU負荷・誤認識の影響を受ける |
| OpenCVのみ | 補助ライブラリ | カメラ取得・画像前処理には適するが、手の意味理解は別途必要 |

結論として、v1の遠隔操作はスマホWeb UIを優先する。カメラ操作は設定から明示的に有効化する補助コントローラーとし、音が出なくなる・暴走する経路を持たせない。

## 7. 非機能要件

- 対応OS: Windows 10 22H2以降 / Windows 11、x64。
- 外部ネットワークなしで基本機能を利用できる。
- AIおよびカメラが失敗しても、オーディオエンジンを停止・クラッシュさせない。
- プリセット読み込みはスキーマバージョンを確認し、未知の項目を保持可能な設計とする。
- 例外、音声デバイスエラー、AIエラーは個人情報を含めずローカルログに記録する。
- 画面UI更新と音声処理は分離し、音声スレッドではロック競合・GC発生を極小化する。

## 8. アーキテクチャ

```text
WPF Native UI ──────────────────┐
Responsive Web UI (phone / PC) ─┼─> Control Command Queue ─> Synth Engine ─> WASAPI Output
MIDI / PC Keyboard ─────────────┤                              │
Gesture Controller ─────────────┘                              └─> State Snapshot → WPF / WebSocket

AI Chord Service ─> OpenAI-compatible local API ─> JSON Validator ─> Progression Store
JSON Stores (presets/settings/progressions) <─────────────── Application Services
```

推奨プロジェクト分割:

```text
src/
  MonoMod.Desktop/       WPF、起動、DI、画面
  MonoMod.Audio/         DSP、発音、音声デバイス
  MonoMod.Domain/        パラメータ、イベント、JSONモデル
  MonoMod.Infrastructure/ JSON永続化、AI API、MIDI、WebSocket
  MonoMod.Gesture/       OpenCV / 手ランドマーク・アダプター
data/
  presets/               ユーザー編集可能な音色JSON
  progressions/          コード進行JSON
  settings.json          非秘匿設定
  schemas/               JSON Schema
web-remote/              スマホ用静的HTML/CSS/JS
tests/
```

## 9. データ契約（ソースコードから分離）

### 9.1 プリセット例 `data/presets/deep-bass.json`

```json
{
  "schemaVersion": 1,
  "id": "deep-bass",
  "name": "Deep Bass",
  "macros": {
    "tone": 46,
    "bite": 24,
    "motion": 18,
    "weight": 68
  },
  "synth": {
    "osc1": { "waveform": "saw", "octave": -1, "level": 0.8 },
    "osc2": { "waveform": "square", "octave": -1, "detuneCents": -7, "level": 0.35 },
    "filter": { "cutoffHz": 420, "resonance": 0.24, "envAmount": 0.55 },
    "ampEnvelope": { "attackMs": 8, "decayMs": 180, "sustain": 0.72, "releaseMs": 110 },
    "filterEnvelope": { "attackMs": 5, "decayMs": 240, "sustain": 0.15, "releaseMs": 160 },
    "glideMs": 45,
    "drive": 0.12,
    "masterDb": -12
  },
  "modulations": [
    { "source": "lfo1", "destination": "filterCutoff", "amount": 0.18, "enabled": true }
  ]
}
```

### 9.2 コード進行例 `data/progressions/a-minor-techno.json`

```json
{
  "schemaVersion": 1,
  "name": "A minor techno",
  "key": "A",
  "scale": "natural_minor",
  "bpm": 120,
  "timeSignature": "4/4",
  "bars": 4,
  "events": [
    { "bar": 1, "beat": 1, "durationBeats": 4, "symbol": "Am", "notes": ["A3", "C4", "E4"], "bassNote": "A1" },
    { "bar": 2, "beat": 1, "durationBeats": 4, "symbol": "F", "notes": ["F3", "A3", "C4"], "bassNote": "F1" }
  ]
}
```

### 9.3 提案セッション例 `data/suggestions/session-20260806.json`

```json
{
  "schemaVersion": 1,
  "id": "session-20260806-001",
  "seed": 482901,
  "status": "draft",
  "constraints": {
    "key": "A",
    "scale": "natural_minor",
    "bpm": 120,
    "mood": "dark techno"
  },
  "macroCandidate": { "tone": 38, "bite": 31, "motion": 22, "weight": 76 },
  "fixedFields": ["weight", "key", "scale"],
  "progressionCandidates": [
    { "id": "p1", "source": "ai", "progressionRef": "candidate-p1" },
    { "id": "p2", "source": "rule-based", "progressionRef": "candidate-p2" },
    { "id": "p3", "source": "ai", "progressionRef": "candidate-p3" }
  ],
  "selectedProgressionId": null
}
```

### 9.4 AI出力の必須契約

- JSON以外の本文・Markdownを禁止する。
- `key`、`scale`、`bpm`、`timeSignature`、`bars`、`events`を必須とする。
- 各eventに `bar`、`beat`、`durationBeats`、`symbol`、`notes`、`bassNote` を必須とする。
- 音名・小節範囲・拍位置・重複をアプリ側で検証する。AI出力を直接DSPへ渡さない。

## 10. 外部依存候補

| 領域 | 候補 | 選定基準 |
| --- | --- | --- |
| UI | WPF + .NET 8 | Windowsネイティブ、デスクトップUIの成熟度 |
| Audio I/O | NAudio または CSCore | WASAPI、MIDI、保守性。DSPの中心は自前実装 |
| JSON | System.Text.Json | .NET標準、ソースとデータ分離 |
| ローカルAI | Ollama等のOpenAI互換API | localhost完結、モデル交換可能 |
| スマホ通信 | ASP.NET Core Minimal API + WebSocket | 同一EXEへの同梱、ブラウザ操作 |
| カメラ | OpenCvSharp | Windowsカメラ入力、前処理 |
| 手認識 | MediaPipe Hands対応バインディング | ランドマーク取得。導入可否をスパイクで検証 |

## 11. マイルストーンと受入基準

### M1: 音が鳴る縦切り（1〜2週）

- 2 VCO、フィルター、Amp ADSR、PC鍵盤、WASAPI出力を実装。
- 256 samplesで連続演奏しても、例外・音切れ・著しいクリックがない。

### M2: パッチとMIDI（1週）

- JSONプリセットの保存・読込、MIDI Note/CC、8本のモジュレーションルートを実装。
- 同一プリセットの再読込後、主要パラメータが一致する自動テストを通過。

### M3: AIコード進行（1週）

- ローカルAI APIへ接続、検証済みJSONを保存・試聴・適用できる。
- AI停止状態で、フォールバック進行が生成され、演奏継続できる。

### M3.5: 提案・確定フロー（3〜5日）

- seed付きのランダム音色候補、コード進行3候補、固定・再提案・確定保存を実装。
- 固定した項目が再提案で変更されず、確定前の操作が既存プリセットを変更しない自動テストを通過。

### M4: 共通リモートWeb UI（1週）

- スマホ・PCブラウザ共通のレスポンシブUI、QR/URL経由のペアリング、主要8操作、切断時Note Offを実装。
- ネイティブUI、スマホ、PCブラウザ間で操作値と提案状態が同期することを確認。
- 同一LAN外から接続できないことを確認。

### M5: ジェスチャースパイク（3〜5日）

- 対象PCでMediaPipe手認識の導入可否・CPU負荷・追従性を測定。
- 30 FPSを維持でき、誤検出時に値が急変しない場合のみ実験機能として採用する。

## 12. リスクと対策

| リスク | 影響 | 対策 |
| --- | --- | --- |
| C#用MediaPipeバインディングの保守性 | カメラ機能が不安定 | インターフェースを分離し、MediaPipe不採用でもOpenCV/別実装に交換可能にする |
| オーディオスレッドでのGC・ロック | ノイズ、音切れ | コマンドキューと不変スナップショットを使い、リアルタイム経路で割当を避ける |
| AIが不正JSONを返す | 進行を適用できない | Schema検証、1回だけ修復、規則ベースのフォールバック |
| LAN操作の誤接続 | 意図しない操作 | LAN限定、短命トークン、1台接続、画面に接続状態を表示 |
| パラメータを絞りすぎて音作りの自由度が不足 | プリセットの魅力が下がる | 詳細DSP値と4マクロの変換カーブをJSON化し、プリセットごとにキャラクターを設計する |
| 大音量・暴走パラメータ | 聴覚・機材リスク | 初期-12dB、上限クランプ、ソフトリミッター、All Notes Off |

## 13. 未決定事項

- アプリ名・アイコン・ライセンス。
- 配布形式（MSIX、インストーラー、自己完結ZIP）。
- AIで使用するローカルモデルとユーザーに要求する最低PC性能。
- MIDI Clock同期と内蔵シーケンサーをMVP後に追加するか。
- MediaPipeバインディングを採用するか、C#から別プロセスへ委譲するか（M5で決定）。
