# Third-party notices

HullForge's decomposition algorithm is a managed port of V-HACD 4.1. This file
records the upstream notices that apply to the ported code, and will be kept
current as further components are ported or referenced.

---

## V-HACD

- Source: https://github.com/kmammou/v-hacd
- License: BSD-3-Clause
- Copyright (c) 2011 Khaled Mamou (kmamou at gmail dot com)

```
Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:
   * Redistributions of source code must retain the above copyright
     notice, this list of conditions and the following disclaimer.
   * Redistributions in binary form must reproduce the above copyright
     notice, this list of conditions and the following disclaimer in the
     documentation and/or other materials provided with the distribution.
   * Neither the name of Khaled Mamou nor the names of its contributors
     may be used to endorse or promote products derived from this software
     without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

The convex hull construction inside V-HACD is credited in the upstream source
to Julio Jerez (Newton Dynamics), distributed under the same BSD-3-Clause
license with a credit comment; that attribution is carried into the HullForge
port wherever that code is ported.

`tools/reference-vhacd/third_party/VHACD.h` is an unmodified copy of
upstream's single header, used only to build the native comparison tool that
produces `tests/HullForge.Reference`'s goldens; it is a dev-only build input,
not part of any published HullForge package.

## LibreMetaverse

- Source: https://github.com/cinderblocks/libremetaverse
- License: BSD-3-Clause
- Copyright (c) 2006-2016, openmetaverse.co; Copyright (c) 2017-2026, Sjofn LLC

Referenced as a dependency of `HullForge.LibreMetaverse` and `HullForge.Cli`
(`LibreMetaverse.Assets`, `LibreMetaverse.ModelFormats`, `LibreMetaverse.Types`).
Not modified or redistributed in source form.
