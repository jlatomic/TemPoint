# TEMPoint Solution – IdentityServer + Blazor WebApp

## ✅ Resumen
Esta solución implementa:
- **IdP central (IdentityServer)** con **OpenIddict + ASP.NET Core Identity**.
- **WebApp TEMPoint** en **Blazor Web App (.NET 8)**.
- **Flujo de login**: BD local primero → si no existe, federación con ADFS/Entra.
- **Roles**: `Admin` y `User`.
- **Mapeo AD→roles** por claim `groups`.
- **Restaurar contraseña** (Pickup en Dev, SMTP en Prod).
- **Puertos**: IdP `7001`, WebApp `7002`.
- **Namespace**: `softvertical.tempoint`.

---

## 📂 Estructura del proyecto
```
TEMPoint_Solution/
└─ src/
   ├─ IdentityServer/           # IdP central
   │  ├─ Controllers/AccountController.cs
   │  ├─ Data/AuthDbContext.cs
   │  ├─ Models/AppUser.cs, Roles.cs
   │  ├─ Services/EmailSender.cs, SmtpEmailSender.cs, AppUserClaimsPrincipalFactory.cs
   │  ├─ Pages/Account/Login.cshtml, Forgot.cshtml, Reset.cshtml
   │  ├─ wwwroot/css/login.css
   │  ├─ appsettings.Development.json
   │  ├─ appsettings.Production.json
   │  └─ Program.cs
   └─ TEMPoint/                 # Blazor WebApp
      ├─ Components/App.razor
      ├─ Components/Layout/MainLayout.razor
      ├─ Pages/Index.razor, Admin.razor
      ├─ wwwroot/css/site.css
      ├─ appsettings.Development.json
      └─ Program.cs
```

---

## 🔐 Credenciales de prueba
- Usuario: `admin@tempoint.local`
- Contraseña: `Passw0rd!123`
- Rol: `Admin`

---

## 🚀 Arranque en desarrollo
1. **LocalDB**
```powershell
sqllocaldb info
sqllocaldb create "MSSQLLocalDB"
sqllocaldb start  "MSSQLLocalDB"
```

2. **IdP (7001)**
```bash
cd TEMPoint/src/IdentityServer
dotnet restore
dotnet run
```
- Dev: `EnsureCreated()` (sin migraciones).
- Seed: roles `Admin`, `User` + usuario admin.

3. **WebApp (7002)**
```bash
cd ../TEMPoint
dotnet restore
dotnet run
```

4. **Probar**
- Accede a `https://localhost:7002` → login en IdP.
- Página `/admin` protegida por política `AdminOnly`.

---

## 🔁 Restaurar contraseña
- Desde login, clic en **Restaurar contraseña**.
- En Dev: email `.eml` en `src/IdentityServer/wwwroot/_emails`.
- En Prod: SMTP real (configurable en `appsettings.Production.json`).

---

## ⚙️ Configuración SMTP (Producción)
`src/IdentityServer/appsettings.Production.json`:
```json
"Email": {
  "Mode": "Smtp",
  "Host": "smtp.midominio.local",
  "Port": 25,
  "EnableSsl": false,
  "User": "tempoint-svc",
  "Password": "<poner-password>",
  "From": "no-reply@midominio.local"
}
```

---

## 🔑 Mapeo de roles desde AD
`appsettings.*.json`:
```json
"RoleMapping": {
  "ADGroups": {
    "Admins": ["<SID-o-ObjectId-grupo-admin>"],
    "Users":  ["<SID-o-ObjectId-grupo-user>"]
  }
}
```

---

## 🛠️ Producción
- Cambia `ConnectionStrings:AuthDb` a SQL Server.
- Ajusta `ExternalIdP` (Authority, Metadata, ClientId, ClientSecret).
- Ejecuta migraciones:
```bash
cd TEMPoint_Solution/src/IdentityServer
dotnet ef migrations add InitAuth -c AuthDbContext
dotnet ef database update -c AuthDbContext
```

---

## ✅ Políticas en TEMPoint
- `AdminOnly` → solo rol Admin.
- `UserOrAdmin` → rol User o Admin.

---

## 🔒 Seguridad
- Usa HTTPS y certificados válidos en producción.
- Configura MFA en ADFS/Entra.
- Revisa logs y health checks.

