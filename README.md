# RzFire

![RzFire](logo.png)

Efecto de fuego para el teclado **Razer Ornata Chroma** sin Razer Synapse.

- Degradado rojo arriba → naranja abajo, con parpadeo y movimiento de llamas.
- Sin servicios, sin macros, sin drivers propios: habla HID directamente con el teclado.
- ~25 MB de RAM en la bandeja del sistema. Sin ventana.
- Si el teclado se desconecta y reconecta, la app lo detecta y reanuda el efecto.

## Requisitos

- Windows 10/11.
- Razer Ornata Chroma (USB VID `0x1532`, PID `0x021E`).
- No requiere Razer Synapse ni Chroma SDK: probado con ambos neutralizados/desinstalados. Si tienes Synapse instalado y abierto, ciérralo: ambos pelean por el teclado.

## Uso

Ejecuta `RzFire.exe`. Aparece un icono en la bandeja con la opción **Salir**.

Arranque con Windows (opcional):

```
reg add HKCU\Software\Microsoft\Windows\CurrentVersion\Run /v RzFire /t REG_SZ /d "\"C:\ruta\a\RzFire.exe\"" /f
```

Para quitarlo:

```
reg delete HKCU\Software\Microsoft\Windows\CurrentVersion\Run /v RzFire /f
```

## Compilar

```
build.cmd
```

Usa el compilador de .NET Framework 4.x incluido en Windows (`csc.exe`). No hace falta instalar nada.

## Cómo funciona

- El teclado expone una interfaz HID de control (MI_02, usage page 1 / usage 2).
- Los informes son *feature reports* de 91 bytes con checksum XOR.
- El fuego se dibuja por software sobre una matriz de 6 filas × 22 columnas a ~30 fps.
- Cada frame se envía con el comando de frame personalizado (`0x0F/0x03`) y se activa el modo custom (`0x0F/0x02`, efecto `0x08`).
- El protocolo está documentado por los proyectos OpenRGB y OpenRazer. No se ha copiado código de ellos.

## Limitaciones

- Solo está calibrado para la Ornata Chroma (PID `0x021E`).
- No controla el ratón ni otros dispositivos Razer.
- El efecto lo mantiene la app en ejecución; si la cierras, el teclado se queda en el último frame.
- Probado sin software de Razer: los drivers HID genéricos de Windows bastan para controlar la luz.
