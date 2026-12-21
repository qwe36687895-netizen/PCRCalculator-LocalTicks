# Source and changes

LocalTicks 2 is an unofficial modification by qwe36687895-netizen with Codex, dated 2026-12-21. Upstream project and license belong to their respective authors. All first-party changes for this version are provided under the MZQ Noncommercial and Source-Sharing License in LICENSE. Existing third-party terms and attribution, including those of Spine and Unity, remain in force.

This version uses the current upstream source directly. The original LocalTicks scheduling contributions authored with Codex for this project are also made available for this branch under the current project license. The older AGPL distribution retains its original terms. No rights in third-party works are relicensed by this notice.

The server edits implement per-unit event scheduling, exact floating-point duration counting, ordered cancellation, worker-local caches, lower allocation overhead, repeat handling and an optional localhost companion. The new revision uses upstream resource locking, memory compaction in both server variants, the current upstream request cloning logic and the NO_FRONT fix. Selector and tests accompany the build. The desktop update uses unmodified upstream source. No private game data is required to inspect the changes.

Public source location is https://github.com/qwe36687895-netizen/PCRCalculator-LocalTicks
