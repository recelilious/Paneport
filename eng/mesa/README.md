<!--
SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
SPDX-License-Identifier: MIT
-->

# Mesa

What `eng/mac/build-kosmickrisp.sh` adds to Mesa, which it builds unmodified from a pinned commit.

- `ios-cross.ini.in`: Meson's cross file for iOS.
- `include/`: headers that stand in for ones that the iOS SDK refuses.
- `requirements.txt`: the Python modules of Mesa's generators, with their hashes.

The pins of Mesa and of Homebrew's bottles are at the top of the script.
