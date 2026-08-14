# MonoMod Bass monorepo

```text
apps/windows/MonoModBass/             Windows WPF + local Web UI standalone app
packages/com.monomodbass.core/        Unity/Windows共通の純粋C#ドメインモデル
packages/com.monomodbass.unity/       Unity Package（音源・Unity UI接続）
docs/                                 共通仕様
```

Windows版は引き続きネイティブUIとブラウザリモートUIを持つ。Unity版はPackage Managerの「Add package from disk」で `packages/com.monomodbass.unity/package.json` を指定して導入する。

Unity EditorはUnity HubからUnity 6.3 LTSを導入した後、CLIでプロジェクト検証・Windowsビルドを行う。
