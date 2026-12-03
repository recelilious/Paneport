// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Metal;

namespace Paneport.IOS;

// What a render loop drives (game-view-and-overlay.md section 4). The loop owns the device, the
// queue, the drawable and the presentation; the renderer only learns the size and encodes one frame
// at a time. A renderer may be attached again after Detach.
internal interface IGameRenderer
{
    // Called on the main thread after the layer is set up, and again whenever the size in pixels
    // changes. The GPU has completed every earlier frame when it is called.
    void Resize(IMTLDevice device, int pixelWidth, int pixelHeight, double scale);

    // Encodes one frame into the buffer for the target. The loop presents and commits the buffer.
    void Encode(IMTLCommandBuffer buffer, IMTLTexture target, double targetTime);

    // Frees the renderer's buffers. Called once the GPU has completed the last frame, also when
    // Resize never ran, so it must tolerate that.
    void Detach();
}
