# permission-api

Power Automate から呼ぶ権限確認 API(ASP.NET Core 8 Minimal API)。
Entra のトークンで呼び出し元を認証し、Graph から社員番号(`employeeId`)を引いて、自前ルールで閲覧可否を返す。

```
Power Automate ─(アプリのトークン + user + resource)─▶ この API ─▶ Graph(employeeId)
                                                          └▶ PermissionRules ─▶ { "allowed": true|false }
```

グループ所属だけで足りる場合は API 不要。→ [docs/power-automate.md](docs/power-automate.md)(パターン1)

## エンドポイント
`GET /permissions/check?user=<upn>&resource=<name>`

| 結果 | 意味 |
|---|---|
| 200 `{allowed}` | 判定結果。ユーザー不明・社員番号なしは `false` |
| 400 | `user` / `resource` 欠落 |
| 401 / 403 | トークン不正 / アプリロール `Permissions.Check` なし |
| 500 `{allowed:false}` | 内部エラー(許可にはならない) |

## 1. Entra の設定
1. **API 用アプリ登録**
   - Application ID URI: `api://<API_CLIENT_ID>`
   - アプリロール追加: 値 `Permissions.Check` / 種類 Applications
   - API のアクセス許可: Graph `User.Read.All`(アプリケーション)+ 管理者の同意
   - クライアントシークレットを発行(Graph 呼び出し用)
2. **フロー用アプリ登録**
   - API のアクセス許可 → `Permissions.Check`(アプリケーション)+ 管理者の同意
   - クライアントシークレットを発行(Power Automate の HTTP アクション用)

## 2. 設定値
| キー | 内容 |
|---|---|
| `AzureAd:TenantId` | テナント ID |
| `AzureAd:ClientId` | API 用アプリのクライアント ID |
| `AzureAd:ClientSecret` | API 用アプリのシークレット(**コミットしない**) |

環境変数では `AzureAd__TenantId` のように `__` で区切る。

## 3. ローカル実行
```
dotnet user-secrets init
dotnet user-secrets set "AzureAd:TenantId" "<id>"
dotnet user-secrets set "AzureAd:ClientId" "<id>"
dotnet user-secrets set "AzureAd:ClientSecret" "<secret>"
dotnet run
```
動作確認用トークン:
```
curl -X POST https://login.microsoftonline.com/<TENANT_ID>/oauth2/v2.0/token \
  -d grant_type=client_credentials -d client_id=<FLOW_APP_CLIENT_ID> \
  -d client_secret=<FLOW_APP_SECRET> -d scope=api://<API_CLIENT_ID>/.default
```

## 4. クラウド(Azure App Service)へデプロイ
```
az group create -n rg-permission-api -l japaneast
az appservice plan create -g rg-permission-api -n plan-permission-api --is-linux --sku B1
az webapp create -g rg-permission-api -p plan-permission-api -n <UNIQUE_APP_NAME> --runtime "DOTNETCORE:8.0"

az webapp config appsettings set -g rg-permission-api -n <UNIQUE_APP_NAME> --settings \
  AzureAd__TenantId=<id> AzureAd__ClientId=<id> AzureAd__ClientSecret=<secret>

dotnet publish -c Release -o out && (cd out && zip -r ../app.zip .)
az webapp deploy -g rg-permission-api -n <UNIQUE_APP_NAME> --src-path app.zip --type zip
```
- 本番ではシークレットを Key Vault 参照(`@Microsoft.KeyVault(...)`)にするか、Managed Identity へ移行する。
- HTTPS のみに限定: `az webapp update -g ... -n ... --https-only true`

## 5. 公開時のセキュリティ チェックリスト
- [ ] 公開パスは `/permissions/check` のみ(Swagger 等を置かない)
- [ ] フロー用アプリ以外にロール `Permissions.Check` を付けない
- [ ] App Service のアクセス制限で IP を絞る(Power Automate の送信元は Microsoft のサービスタグ。範囲が広いのでトークン検証と併用)
- [ ] Graph 権限は読み取り(`User.Read.All`)のみ
- [ ] Application Insights を有効にし、401/403 急増のアラートを設定
- [ ] シークレットの有効期限を管理(切れるとフローが止まる)
- [ ] フロー側 HTTP アクションの「セキュリティで保護された入力/出力」を有効化
- [ ] フローは失敗時に**拒否**へ倒す

## 6. フロー側の設定
[docs/power-automate.md](docs/power-automate.md) を参照(Graph 直接 / 自前 API の2パターン)。

## 構成
| ファイル | 役割 |
|---|---|
| `Program.cs` | JWT 検証、ロール要求、エンドポイント |
| `GraphEmployeeLookup.cs` | Graph で `employeeId` 取得(5 分キャッシュ) |
| `PermissionRules.cs` | 社員番号→リソースのルール(**サンプル。DB に置換**) |

## 未対応・既知の制限
- `dotnet build` / 実行 / デプロイ手順は未検証(`az` のオプション名は変わりうる)
- 自動テストなし
- `PermissionRules` はメモリ上のサンプルデータ
- Graph のキャッシュは単一インスタンス内のみ(スケールアウト時は各インスタンスで保持)
