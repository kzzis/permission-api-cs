# Power Automate から権限確認する 2 パターン

どちらも、呼び出し元アプリ(フロー用)を Entra に登録し、HTTP アクションの認証に
**Active Directory OAuth** を使います。シークレットは環境変数(シークレット型)か Key Vault に置いてください。

| | パターン1: Graph 直接 | パターン2: 自前 API |
|---|---|---|
| 向く判定 | 「このグループに入っているか」 | 社員番号・案件など細かいルール |
| 自分のサーバー | 不要 | 必要(このリポジトリ) |
| Audience | `https://graph.microsoft.com` | `api://<API_CLIENT_ID>` |
| 付与する権限 | Graph アプリケーション権限(下記) | API のアプリロール `Permissions.Check` |

---

## パターン1: Graph 直接(自前 API なし)

**Entra**
- フロー用アプリに Graph のアプリケーション権限を付け、管理者の同意を行う。
  `checkMemberGroups` に必要な権限は `GroupMember.Read.All` か `User.Read.All` 系(要確認: 公式ドキュメントの "Permissions" 表)。

**HTTP アクション(コードビュー)**
```json
{
  "type": "Http",
  "inputs": {
    "method": "POST",
    "uri": "https://graph.microsoft.com/v1.0/users/@{variables('upn')}/checkMemberGroups",
    "headers": { "Content-Type": "application/json" },
    "body": { "groupIds": ["<閲覧許可グループのオブジェクトID>"] },
    "authentication": {
      "type": "ActiveDirectoryOAuth",
      "authority": "https://login.microsoftonline.com",
      "tenant": "<TENANT_ID>",
      "audience": "https://graph.microsoft.com",
      "clientId": "<FLOW_APP_CLIENT_ID>",
      "secret": "@parameters('flowAppSecret')"
    }
  },
  "runtimeConfiguration": { "secureData": { "properties": ["inputs", "outputs"] } }
}
```

**条件**: `@greater(length(body('HTTP')?['value']), 0)` が true なら許可。

---

## パターン2: 自前 API(このリポジトリ)

**Entra**
- API 用アプリ: Application ID URI `api://<API_CLIENT_ID>`、アプリロール `Permissions.Check`(種類: Applications)、Graph `User.Read.All`(アプリケーション)+ 管理者同意。
- フロー用アプリ: API のアクセス許可 → `Permissions.Check` を追加 + 管理者同意。

**HTTP アクション(コードビュー)**
```json
{
  "type": "Http",
  "inputs": {
    "method": "GET",
    "uri": "https://<API_HOST>/permissions/check",
    "queries": {
      "user": "@{variables('upn')}",
      "resource": "sales-report"
    },
    "authentication": {
      "type": "ActiveDirectoryOAuth",
      "authority": "https://login.microsoftonline.com",
      "tenant": "<TENANT_ID>",
      "audience": "api://<API_CLIENT_ID>",
      "clientId": "<FLOW_APP_CLIENT_ID>",
      "secret": "@parameters('flowAppSecret')"
    }
  },
  "runtimeConfiguration": { "secureData": { "properties": ["inputs", "outputs"] } }
}
```

**条件**: `@equals(body('HTTP')?['allowed'], true)` が true なら許可。

---

## 共通の注意(fail closed)
- HTTP アクションが失敗(401/403/500/タイムアウト)した場合に「許可」へ流れないよう、
  条件の「いいえ」側(拒否)を既定にし、失敗時の run-after も拒否側へつなぐ。
- `upn` はトリガーから得た実行ユーザーのメールを使う。ユーザー入力をそのまま渡さない。
