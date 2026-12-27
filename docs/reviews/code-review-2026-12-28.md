# コードレビュー・修正の検証結果 (2026-12-28)

全コードの精査、最適化、不要な実行コードの削除、XMLドキュメントコメント、テストの追加を行った。対象は `df11779c`。

- 領域別と観点別（並行性、信頼境界、直列化、性能、未使用コード）に分けて調べ、指摘は別の担当が反証を試みてから採用した。残ったのは、不具合・改善点 211件（重大 2、中 35、小 174）と、仕様の判断が必要な 58件。
- 修正は単位ごとに分け、実装に関わっていない担当がレビューした。不具合の修正には、修正前に失敗し修正後に成功する回帰テストを付けた。付けられなかったものは、コミットの説明か、下の「検証していないこと」に書いた。
- コメントアウトされたコードは1行も消していない（`df11779c` と機械的に比較）。

## 修正した主な不具合

### 起動・終了・Vault

- **新しい鍵と Vault の変更が、正常終了するまでメモリにしかなかった。** 起動の準備が終わったときと、Vault を変えるコマンドのたびに保存する。内容が変わっていなければ書き込まない。
- **SIGTERM / SIGHUP（`docker stop` など）で、保存せずにプロセスが終わっていた。** 順に停止し、保存してから終わる。コンソールのウィンドウを閉じたときも、保存が終わるまで待つ。マシンの停止を待つ時間は 10秒から 3秒にした（OS に打ち切られる前に保存するため）。
- **保存の途中で残った `Vault.th.tmp` を無視し、次の保存で消していた。** 読めるなら復元する。
- **別のプロセスが保存した Vault を上書きしていた。** 変更を検出し、元のファイルを `Vault.th.<UTC時刻>` に残す。
- 二重起動の検査がパスの文字列の比較だったため、別の書き方のパスなら同じデータディレクトリを2つのプロセスで開けた。データディレクトリの `Lock` ファイルをロックする。
- 起動時に作る鍵が、同じ名前の鍵ではない項目を上書きしていた。打ち間違えた秘密鍵を「名前」とみなし、新しい鍵で起動していた。どちらも起動を中断する。
- 直列化できない項目を、何も表示せずに Vault から消していた。入れ子の Vault の変更が保存されないことがあった。
- シンボリックリンクの Vault を保存すると、リンクが通常のファイルに置き換わっていた（Unix）。
- コマンドラインが、シェルが引用符を外したあとの文字列から解析され、`,`、`|`、引用符、波括弧で値が切れていた。各引数を1つの値として扱う。

### 署名・検証

- **`Contract` が、受信した識別子の長さと証明の型を検査していなかった。** 署名が有効なまま、Evidence や Linkage の内容を変えられた。
- `ValueProof`、`TransferProof`、`TransferProof2`、`RequestMergeProof` が、含まれる値、Credit、鍵を検証していなかった。必須のメンバーがない受信データで、`false` を返さずに例外を投げていた。
- 前のマージャーより先に署名すると成功を返すのに、その署名は決して検証できなかった。
- **`CredentialNodes.TryAdd` と `CredentialLinks.TryAdd` が、有効なデータを受け取ると自分のロックで止まっていた。**
- `Equals(object)` と `GetHashCode` が `Equals(T)` と食い違う型があった。

### ネットワーク・リモートコンソール

- リモートコマンドの出力の行の順序が入れ替わっていた。送信側で順に送る。
- リモートの利用者の入れ子のコマンドが、サーバーのコンソールの Ctrl+C と Ctrl+Q を奪っていた。
- `add-certificate-relay` が、2つ目のリレーを追加できなかった。
- 接続中に取り消した `restart-remote-container` が、それでもコンテナを再起動していた。ほかのコマンドも、取り消しのあとに処理を続けていた。
- 終了の要求で実行中のコマンドが止まった直後に、コンソールが次の行を実行することがあった。
- マシンの例外がコンソールにしか出ず、マシンはそのまま止まっていた。ログに残し、ストレージの一時的な失敗では止めない。
- `-Node` や鍵を打ち間違えた `remotedata` と `remotebench` が、何も表示せずに環境変数のノードや鍵で送信していた。

### コマンド・秘密情報

- 解析できない `-Domain` の値（秘密鍵を含む）と、バッチのコマンドを、ログに書いていた。
- `new-batch` が複数行を1つのコマンドにつないでいた。`sign-evolproof` が、未署名の証明をすべて拒否していた。
- 解析できない文字列の値が既定値に置き換わり、エラーにならなかった。
- 失敗した接続や操作を、エラーではなく情報として記録するか、何も表示しないコマンドが多数あった。

### プロジェクト

- **ベンチマークが1つも動かなかった**（BenchmarkDotNet 0.15.8 は .NET 11 を知らない）。0.16.0-preview.2 に更新した。
- `publish.yml` でも警告をエラーとして扱う。`Measure-Coverage.ps1` は、チェックアウト直後にも動く。

## アロケーション・性能

ホットパスを測り、効果が確認できた変更だけを残した。T3cs の署名・検証・解析・比較、マージャー、ネットワークサービスは、もともと無駄がなかった（署名 約17 µs・88 B、検証 約56 µs・0 B）。20件以上の案は、効果がないか小さいため採用しなかった。

| 対象 | 変更前 | 変更後 |
| --- | ---: | ---: |
| リモートコンソールへの100行の出力（片道 25 ms） | 1.54 s | 0.06 s |
| 同（ループバック） | 42 ms・513 KB | 16 ms・62 KB |
| 終了 | 93〜97 ms | 40〜44 ms |
| マスターキーからの鍵の導出（起動時） | 24.4 ms・645〜744 KB | 9.8 ms・140 KB |
| `Contract.GetHashCode` | 55 ns・40 B | 4.4 ns・0 B |

起動から Running までの時間は、測定の誤差の範囲で変わらない（起動の準備のあとに加えた Vault の保存は、変更がなければ約 4 ms）。空のディレクトリでの最初の起動だけは、作った鍵を使う前に保存するため、Running まで約 50 ms 長い（終了は約 50 ms 短い）。`Contract.Equals` は内容を比べるようになり、5 ns から 677 ns になった（呼び出し元の `Linkage.TryCreate` は約 220 µs）。

`LpSignatureBenchmark` を追加し、`LpAllocationBenchmark` を広げた。

## 削除した実行コード

- 読まれないフィールド、注入されるだけのサービス、結果に影響しない代入や条件、到達しない分岐、基底クラスと同じ override、呼び出し元のないメンバー。
- 空の公開クラス `AuthorityHelper` と `PointExtensions`。
- 使われていない公開メンバーのうち、設計の途中に見えるものは残した（下の「未使用、または効果のない公開メンバー」）。

## XMLドキュメントコメント

公開のクラス、構造体、レコード、インターフェースは 432件中 48件にしか説明がなかった。現在の 489件すべてに付けた（partial の型は、主な宣言だけ）。既存のコメントはコードと照合し、事実と違うもの、足りないものを直した。

## テスト

| | 修正前 | 修正後 |
| --- | ---: | ---: |
| テスト | 272件 | 996件 |
| Lp の手書きコードの行カバレッジ | 3,738 / 6,523 = 57.30% | 6,225 / 6,819 = 91.29% |

残りは、Lp の実際の鍵が必要な処理、開発者用のコマンド（`test`、`benchmark`、`mics` など）、判断待ちのコード、呼び出し元のないコード、単純なプロパティ。

## 利用者に見える変更

- `-VaultPass` の値がカンマなどで切れていた Vault は、一度だけ、切れたあとの短いパスワードで開く必要がある。
- 値がない、または変換できないオプションを、起動時に表示する（従来は何も表示せずに無視していた）。起動は続く。
- マージャーやピアのコードに、無効な秘密鍵や、鍵として読めない Vault の項目を指定すると、起動を中断する。
- データディレクトリに `Lock` ファイルができる。旧版と新版の二重起動は検出できない。
- `MergerConfiguration.MaxCredits` が 0 の構成は、既定値の 1,000,000 になる。
- `new-vault` などが、未定義の番号の `-kind` と `-lifetime` を拒否する。鍵と識別子の後ろに余分な文字があると拒否する。
- `MasterKey` の後ろに余分な文字があると、エラーを表示し、マスターキーなしで起動する（従来は余分な文字を無視した）。
- シェルが外さない引用符（cmd.exe や `launchSettings.json` の一重引用符など）は、値の一部になる。`-VaultPass 'abc'` のパスワードは、`abc` ではなく引用符を含む。`-DataDirectory 'C:\My data'` や、引用符で囲まない `-Domain {Name=a, Code=b}` は空白で切れるので、二重引用符で囲む。
- SIGTERM と SIGHUP で終わったときの終了コードは、143 と 129 ではなく 0 になる。終了の確認はしない。
- `Vault.th.<UTC時刻>` には、その時点の鍵とパスワードが残る。あとで鍵を削除してもパスワードを変えても反映されないため、不要になったら手で削除する。
- 旧版が1つのコマンドにつないで保存したバッチは、そのまま残る。`change-batch` で入れ直す。
- `sign-evolproof` は、証明を複数行ではなく1行で出力する。
- `restart-remote-container` は、指定した鍵が無効なら中断する（従来は環境変数の鍵を使った）。オーソリティと Vault の名前も指定できる。
- `IMergerAdministration.AssignDomain` は未実装なので、`Success` ではなく `NotSupported` を返す。
- `CreateEquityCredit`、`PingSubcommand.Ping`、`NetsphereHelper.Get`、`RobustConnection.Get` に省略可能な引数が増えたため、呼び出し側の再ビルドが必要。`RobustConnection.AuthenticationDelegate` は、2つ目の引数で取り消しのトークンを受け取る（呼び出し側の修正が必要）。約30のコマンドとマシンは、公開コンストラクタの引数が変わった（依存性の注入で作る場合は影響しない）。

## 判断が必要な点

影響の大きいものは [BACKLOG.md](../BACKLOG.md) の B31 以降にある。次の項目は影響が小さいか、まだ使われていないコードにあるため、ここだけに記録する。

### 値・証明・ドメイン

- `EvolProof.Validate` は、譲渡先の Credit と、付属する `DestinationIdentity` のマージャーが違っていても受け入れる。
- `CreditIdentity` のコンストラクタは、4つ目以降のマージャーを何も言わずに捨てる。
- `Order.Validate` は、範囲外の数量と未定義の種類を受け入れる。`MergedEvidence` は、範囲外の数量を受け入れる。
- `Proof` のユニオンに登録していない型は定数として署名され、署名が内容を保証しない。パッケージの利用者が型を追加した場合だけ起きる。
- `NodeProof.IsAuthorized` はノード自身が署名するため、自分で「承認済み」と名乗れる。
- 証明の `Equals` は内容の一部を比べない。数量だけが違う未署名の証明は等しい。
- ドメインのルートは、発行者をマージャーとみなした Credit を管理する。ドメインが別の発行者を指定していれば、別の Credit になる。
- 暗号化した `CryptoKey` は、元の公開鍵の 32ビットのハッシュを含む。候補の鍵の一覧があれば、持ち主を特定できる。
- 期限の切れた Credential は、再起動まで有効なままになる。2つのノードで順序が違うとハッシュが一致せず、毎回すべての一覧を交換する。
- `CryptoTransferProof` の元の鍵には、署名から外すレベルが付いているが、直列化されて相手に渡る。
- `FlatCredit` は `CreditBase` のユニオンに登録されておらず、保存すると失われる。`OwnerData` の2つのコレクションにはロックがなく、変更と、保存や列挙が重なりうる（今は変更するコードがない）。
- `LpDogmaMachine` は Evol の数量をマージャーに渡す。コメントと `lp-create-credit` では発行者に渡す。
- リンカーだけのノードは Lp の管理サービスを提供しないが、`SignLinkage` を実行できるのはリンカーだけである。
- `Authority` は 32バイトより長いシードを受け入れるが、`GetSeedKey()` が例外を投げる。
- Credit やノードが空の証明は、文字列にすると読み戻せない。
- ドメインのルートは `Scout` に答えるたびに自分の署名を検証する（18 µs で済むところが 78 µs）。

### コマンド・起動

- リモートコンソールは、1分間入力がないと閉じる。リモートコマンドも、対話型を含めて1分で終わる。
- リモートの入力の要求に、コマンドの番号が含まれない。取り消しを無視するコマンドが、次のコマンドの中で入力を求めることがある。
- `new-vault -kind string` は、文字列の最初の1語だけを保存する。
- パスワードの入力は 100文字で切れるが、`-VaultPass` は切れない。
- 新しい Vault のファイルは、Linux と macOS ではほかの利用者も読める（内容は暗号化されている）。
- `NodeName` のないノードは、OS のバージョンを公開する。
- コマンドの実行中は Ctrl+C が効かないが、起動時の表示では終了できることになっている。
- `Builder.Build(string[])` は、要素を空白でつないで解析し直す。`LpConsole` は影響を受けない。
- CrystalData のファイル操作の制限時間は既定の 3秒で、極端に遅いディスクでは起動や保存に失敗する。

### 未使用、または効果のない公開メンバー

`LpBase` の `IsFirstRun`、`IsConsole`、`TryLoadUtf8Async`、`SaveUtf8Async`、`ModestLogger.SetLogger`、`StringHelper.UnwrapQuote`、`LpConstants.SeparatorSymbol`、`Merger.GetEquityCreditPoint`、`LpDogmaMachine.Count`、`MergerRemote.NestedCommand.RemoteKey`、`RemoteUserInterfaceReceiverAgent.CancellationToken`、`BenchmarkSubcommand.CurveName`、`GCSubcommand` と `MicsSubcommand` の `LpUnit`、`operate-credit` の `NestedCommand` の `SeedKey` と `CreditIdentity`、`CryptoKey.SubIdMaxLength`、`NodeProof.DefaultValidMics`、`TruncateExpirationSeconds`、`DomainControl.Prepare` の `unitContext`、空のクラス `LinkagePoint`、`Product.Run` の引数 `options`（無視される）、`LpBase.Initialize` の `defaultMode`、`LpBoardService.CreateBoard`（`test` から呼ばれるが、まだ何も作らない）、`MergerBase.lpBase`、`Proof.Account`、`TruncateExpirationMics`、`Credit.MaxBinarySize`、`OrderFeeType`（`OrderFee.Type` は `OwnerFeeType` を使う）、`test -count`、`show-domain-machine`（登録済みだが、何も表示しない）、`InfoSubcommandLp`（登録されていない）、`TestOnlyFilter`、`MergerOrTestFilter`、`TemporaryMemoryLogFilter`、クリスタル `Mono`（毎回読み書きするが使わない）、`NodeControlMachine` のコマンド `ShowStatus`、`Batch.ShowCommands(string[], ILogger)`（コマンドをログファイルにも書く。今は使われない）、`strings-*.tinyhand` の 13 の文字列（`Success.Deserialized`、`Success.NodeAdded`、`Error.KeyVault`、`Error.Authorization`、`Vault.NotAvailable`、`Vault.AddSuccess`、`Subcommands.NodeKey.Changed`、`Subcommands.NodeKey.InvalidKey`、`Peer.ParseFailure`、`Peer.CodeFailure`、`Peer.Confirmation`、`Dogma.NoLpKey`、`Domain.ServiceEnabled`）。

`Benchmark` と `Playground` の `NodeAddress`、`ByteArrayPoolObsolete`、`FixedArrayPoolObsolete`、`NullFilter`、`Program.DebugRun` などは、コメントアウトされたコードから使われるか、まったく使われない。使う場合は、先に `DualAddress.TryParse`（不正な文字列でも `true` を返す）と `NodeAddress.TryParse`（IPv6 のポートが 0 になる）を直す。

### 依存ライブラリ

- SimpleCommandLine: 型付きのオプション（`operate-credit` の `CreditIdentity` など）のメンバー名を間違えても、識別子などの値が読めなくても、エラーにせず既定値を使う。そのため、別の Credit を操作することがある。列挙型は未定義の番号を受け入れる。
- Netsphere: `Connect`、`SetAuthenticationToken` と一部の呼び出しに取り消しのトークンがない。Linux では、`NtpCorrection` の名前解決を取り消せない。
- Tinyhand: `MaxLength` が、復元時に init 専用のメンバーに適用されない。

## 検証していないこと

- `remote` でつないだ実機の2台、Windows のシャットダウン、macOS、長時間の運転。キー入力とウィンドウを閉じる操作は、疑似コンソールで確認した。Linux は WSL でテストと起動・終了を確認した。
- Lp の実際の鍵が必要な処理（`LpDogmaHelper`、`lp-create-credit` の成功）。
- GitHub Actions 上のワークフロー。
