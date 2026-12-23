# A Better Healthcare System

Version 2.0.0 targets SPT 5.0.0 (BepInEx 6 / IL2CPP).

The mod lets you walk while performing surgery. Sprinting, jumping, and prone movement remain blocked during the operation to prevent the surgical animation from desynchronizing. Movement can be enabled or disabled with `General.EnableMovementDuringSurgery` in the BepInEx configuration.

## Installation

Place `A Better Healthcare System.dll` in:

`[SPT game folder]\BepInEx\plugins\A Better Healthcare System\`

## Build

Build with the .NET 10 SDK:

```text
dotnet build
```

The project uses the SPT 5.0 package feed configured in `nuget.config`.
