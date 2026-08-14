# MonoMod Bass

WindowsネイティブUI（WPF）と、スマホ・PCブラウザ共通のWebリモートUIを持つ、4マクロのモノフォニック・ベースシンセです。

## 起動

```powershell
dotnet run --project .\MonoModBass.csproj
```

起動後、WPF画面に表示されるURLを同一LAN上のスマホまたはPCブラウザで開きます。初回にWindows Defender Firewallのネットワーク許可を求められた場合は、プライベートネットワークだけを許可してください。

## 操作

- `Tone` / `Bite` / `Motion` / `Weight` の4マクロのみを音色操作として公開します。
- `Suggest`でランダムな音色と3つのコード進行候補を作ります。
- 気に入ったマクロは`Lock`し、再提案時にも保持できます。
- `Confirm & Save`で`data/presets/`へJSONを保存します。

現在のコード進行生成は、ローカルで完結する規則ベース実装です。ローカルAI APIアダプターは次の実装段階でこの候補生成器に追加します。
