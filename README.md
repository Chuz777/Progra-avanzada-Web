# Progra-avanzada-Web
Concesionario

Concesionario


# ConcesionarioN

Sistema web de gestión para concesionaria de vehículos, motos, accesorios, reservas, ventas, taller mecánico y dashboard, desarrollado con **ASP.NET Core MVC**, **Entity Framework Core** y **SQL Server**.

---

## Requisitos previos

* **.NET SDK** (versión 8.0 o superior compatible con el proyecto)
* **SQL Server** (LocalDB, Express o instancia completa en ejecución)
* **Visual Studio** (con la carga de trabajo *ASP.NET y desarrollo web*) o **VS Code** con el C# Dev Kit

---

## Pasos para ejecutar el proyecto

### 1. Abrir la solución o carpeta del proyecto
Abre el archivo `.sln` en Visual Studio o abre una terminal dentro de la carpeta del proyecto (`ConcesionarioN`).

### 2. Configurar la cadena de conexión a SQL Server
Revisar `appsettings.json` (o configurar la cadena de conexión local de forma segura con **User Secrets** para no subir credenciales al repositorio):

```bash
dotnet user-secrets init
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=(localdb)\\mssqllocaldb;Database=ConcesionarioNDb;Trusted_Connection=True;MultipleActiveResultSets=true"
