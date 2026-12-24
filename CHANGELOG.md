# Changelog

## [0.9.0](https://github.com/prosody-events/prosody-cs/compare/v0.8.0...v0.9.0) (2026-12-17)


### Features

* **deps:** upgrade prosody to 0.10.0 ([#183](https://github.com/prosody-events/prosody-cs/issues/183)) ([ce658fc](https://github.com/prosody-events/prosody-cs/commit/ce658fc2f0cad77b01e7f98c19f4f1078829a608))

## [0.8.0](https://github.com/prosody-events/prosody-cs/compare/v0.7.0...v0.8.0) (2026-11-17)


### Features

* **deps:** upgrade prosody to 0.9.0 ([#167](https://github.com/prosody-events/prosody-cs/issues/167)) ([8410309](https://github.com/prosody-events/prosody-cs/commit/841030959b48fd1004251d82edad062ddb2a3d3f))

## [0.7.0](https://github.com/prosody-events/prosody-cs/compare/v0.6.1...v0.7.0) (2026-11-13)


### Features

* **deps:** upgrade prosody to 0.8.0 ([#158](https://github.com/prosody-events/prosody-cs/issues/158)) ([a33cfce](https://github.com/prosody-events/prosody-cs/commit/a33cfcefc6d02db5246e6ea45d53d03b213dffbe))


### Bug Fixes

* **deps:** upgrade dependencies ([#156](https://github.com/prosody-events/prosody-cs/issues/156)) ([f40382e](https://github.com/prosody-events/prosody-cs/commit/f40382e66d39a51651b3a5008de5e4185eb36e7b))

## [0.6.1](https://github.com/prosody-events/prosody-cs/compare/v0.6.0...v0.6.1) (2026-10-13)


### Bug Fixes

* **deps:** upgrade prosody to 0.7.1 ([#135](https://github.com/prosody-events/prosody-cs/issues/135)) ([c157de7](https://github.com/prosody-events/prosody-cs/commit/c157de76eb4eae5af23d06c3028237ad750437e2))

## [0.6.0](https://github.com/prosody-events/prosody-cs/compare/v0.5.1...v0.6.0) (2026-10-02)


### Features

* **deps:** upgrade prosody to 0.7.0 ([#117](https://github.com/prosody-events/prosody-cs/issues/117)) ([7cad6f7](https://github.com/prosody-events/prosody-cs/commit/7cad6f7c8cb8f52100cfaad27a089bfe992d09d3))


### Bug Fixes

* contain logger exceptions in LogSinkBridge ([#104](https://github.com/prosody-events/prosody-cs/issues/104)) ([eac7990](https://github.com/prosody-events/prosody-cs/commit/eac79900e9e8b3ff81b3431c5999f6b985e1a53d))
* **release:** match prosody-ffi in Cargo.lock ([#128](https://github.com/prosody-events/prosody-cs/issues/128)) ([db477c5](https://github.com/prosody-events/prosody-cs/commit/db477c591b0e339cfe6c1ff9587bc989597907a8))

## [0.5.1](https://github.com/prosody-events/prosody-cs/compare/v0.5.0...v0.5.1) (2026-08-20)


### Bug Fixes

* update mimalloc for thread lifecycle safety ([#92](https://github.com/prosody-events/prosody-cs/issues/92)) ([52a5e0d](https://github.com/prosody-events/prosody-cs/commit/52a5e0d1e94dbe647e47fc00b13867e1bee72176))

## [0.5.0](https://github.com/prosody-events/prosody-cs/compare/v0.4.0...v0.5.0) (2026-08-19)


### Features

* add subsystem requests ([#84](https://github.com/prosody-events/prosody-cs/issues/84)) ([7b41f3a](https://github.com/prosody-events/prosody-cs/commit/7b41f3acc9d4dc828da9c79cba00b1d5551e61e2))
* add typed excise records and requests ([#85](https://github.com/prosody-events/prosody-cs/issues/85)) ([ee03f8f](https://github.com/prosody-events/prosody-cs/commit/ee03f8fadc9c82f2210b6c000b29f6e88c78d898))
* expose published keyed state ([#72](https://github.com/prosody-events/prosody-cs/issues/72)) ([411860e](https://github.com/prosody-events/prosody-cs/commit/411860eec836fde49e0232957cbb66982afac836))


### Bug Fixes

* **logging:** flush telemetry on client dispose and process exit ([#66](https://github.com/prosody-events/prosody-cs/issues/66)) ([9972442](https://github.com/prosody-events/prosody-cs/commit/9972442e39d750554a2623dc6a4fa65ea6a1a629))
* **release:** build Linux package in compatibility container ([#65](https://github.com/prosody-events/prosody-cs/issues/65)) ([038102a](https://github.com/prosody-events/prosody-cs/commit/038102a5916140bb99086f41b158848cb4e4aca2))
* **release:** preserve retry version ([#68](https://github.com/prosody-events/prosody-cs/issues/68)) ([de927c9](https://github.com/prosody-events/prosody-cs/commit/de927c97c6c070db255811b4d03bd0a4163404da))
* **release:** propagate package version to tests ([#69](https://github.com/prosody-events/prosody-cs/issues/69)) ([81af81e](https://github.com/prosody-events/prosody-cs/commit/81af81e6fdb75d53023e114a892943343f46d833))
* surface send cancellation as OperationCanceledException ([#80](https://github.com/prosody-events/prosody-cs/issues/80)) ([a9936d1](https://github.com/prosody-events/prosody-cs/commit/a9936d12ae942fb6e5965843e7be5815f0a4def2))

## [0.4.0](https://github.com/prosody-events/prosody-cs/compare/v0.3.1...v0.4.0) (2026-07-21)


### Features

* **state:** add durable keyed state ([#60](https://github.com/prosody-events/prosody-cs/issues/60)) ([de7c129](https://github.com/prosody-events/prosody-cs/commit/de7c129a7b6f6ad4da8b1217381ffc230a50ef5e))


### Bug Fixes

* **release:** restore published release boundary ([6f8491e](https://github.com/prosody-events/prosody-cs/commit/6f8491ec8ebe1078727b5846e3e7846ec2c90001))

## [0.3.1](https://github.com/prosody-events/prosody-cs/compare/v0.3.0...v0.3.1) (2026-06-30)


### Bug Fixes

* **release:** enable SourceLink with snupkg symbol package ([#36](https://github.com/prosody-events/prosody-cs/issues/36)) ([30fd7cc](https://github.com/prosody-events/prosody-cs/commit/30fd7cce7a2843cce99ce22a2710a704b987f745))

## [0.3.0](https://github.com/prosody-events/prosody-cs/compare/v0.2.0...v0.3.0) (2026-05-18)


### Features

* **deps:** upgrade prosody to 0.4.0 ([#27](https://github.com/prosody-events/prosody-cs/issues/27)) ([db62aab](https://github.com/prosody-events/prosody-cs/commit/db62aab66bb7dc032cb56e46751be8eb4d28cfc5))

## [0.2.0](https://github.com/prosody-events/prosody-cs/compare/v0.1.3...v0.2.0) (2026-05-11)


### Features

* **deps:** upgrade prosody to 0.3.0 ([#19](https://github.com/prosody-events/prosody-cs/issues/19)) ([4ffaded](https://github.com/prosody-events/prosody-cs/commit/4ffadedd67d84aae9395d627c4836fc9ba460603))
* typed handlers, AOT-aware JSON config, trim-clean send/subscribe overloads ([#11](https://github.com/prosody-events/prosody-cs/issues/11)) ([88ddd2e](https://github.com/prosody-events/prosody-cs/commit/88ddd2ed1fe3e8d2d57a502c39423cbd98bfbac4))


### Bug Fixes

* **release:** switch csproj updater to generic to preserve formatting ([#26](https://github.com/prosody-events/prosody-cs/issues/26)) ([39a4366](https://github.com/prosody-events/prosody-cs/commit/39a4366f76a8a70c7c3a1330b53df975b06dce01))


### Performance Improvements

* adopt prosody 0.2 binary codec to reduce allocation and re-serialization ([#12](https://github.com/prosody-events/prosody-cs/issues/12)) ([40f21cc](https://github.com/prosody-events/prosody-cs/commit/40f21cc1808ae74e20b104eb037da3631b26a644))
* **deps:** migrate from jemalloc to mimalloc v3 ([#16](https://github.com/prosody-events/prosody-cs/issues/16)) ([7b0ee24](https://github.com/prosody-events/prosody-cs/commit/7b0ee24db09575131be8852648817f7cb9076610))
* extract event metadata in C# and remove SendRawAsync ([#14](https://github.com/prosody-events/prosody-cs/issues/14)) ([2131adf](https://github.com/prosody-events/prosody-cs/commit/2131adfb366017b5edad5f98047a058372340694))

## [0.1.3](https://github.com/prosody-events/prosody-cs/compare/v0.1.2...v0.1.3) (2026-04-22)


### Bug Fixes

* **tracing:** record error status and exception on failed handler spans ([#8](https://github.com/prosody-events/prosody-cs/issues/8)) ([2ac968c](https://github.com/prosody-events/prosody-cs/commit/2ac968ce7e898aea51c2c50200d9cb20b82cd80a))

## [0.1.2](https://github.com/prosody-events/prosody-cs/compare/v0.1.1...v0.1.2) (2026-04-20)


### Bug Fixes

* **deps:** upgrade prosody to 0.1.2 ([#6](https://github.com/prosody-events/prosody-cs/issues/6)) ([a1d6854](https://github.com/prosody-events/prosody-cs/commit/a1d685473dc5acd4b0bcd15d7b3dbf76cb404e67))

## [0.1.1](https://github.com/prosody-events/prosody-cs/compare/v0.1.0...v0.1.1) (2026-04-15)


### Bug Fixes

* restore cross + QEMU for linux-arm64 build and test ([#4](https://github.com/prosody-events/prosody-cs/issues/4)) ([d7f2ff5](https://github.com/prosody-events/prosody-cs/commit/d7f2ff541ad2a4751cf3ea8897a29f4695f51aa5))

## 0.1.0 (2026-04-15)


### Features

* add admin client, integration tests, and project improvements ([cc5d5ac](https://github.com/prosody-events/prosody-cs/commit/cc5d5ac4ce586c3fb67ef3a86c6abbbdd7c401be))
* add fluent builder pattern for client configuration ([#4](https://github.com/prosody-events/prosody-cs/issues/4)) ([9030738](https://github.com/prosody-events/prosody-cs/commit/9030738d88f5f58e21989e2a2b0465180b63b0bb))
* add GitHub Actions workflows for CI/CD ([232c0a0](https://github.com/prosody-events/prosody-cs/commit/232c0a0dabc04d2356a3cc0c0f33f8a38b1e853a))
* add logging integration with tracing-subscriber ([1f4fbb8](https://github.com/prosody-events/prosody-cs/commit/1f4fbb8e0d7e220860c13ee64db542c168713b4d))
* add OpenTelemetry trace context propagation ([3046761](https://github.com/prosody-events/prosody-cs/commit/3046761cddcb3594feca419174084c060d75dd85))
* add permanent error classification for handlers ([5f91ed7](https://github.com/prosody-events/prosody-cs/commit/5f91ed7de9889e659efe92fe21e6b0f3ef5603a9))
* add ProsodyLogging.ResetForTesting() public method ([#18](https://github.com/prosody-events/prosody-cs/issues/18)) ([2560481](https://github.com/prosody-events/prosody-cs/commit/25604812cd188889844f948aeea606dafca158f2))
* add telemetry emitter support ([#22](https://github.com/prosody-events/prosody-cs/issues/22)) ([708a396](https://github.com/prosody-events/prosody-cs/commit/708a3967d1465a7249b2bb5dc3c00af4b0a78b68))
* C# client with UniFFI bindings ([a59a625](https://github.com/prosody-events/prosody-cs/commit/a59a625fe4397fdcccb5fd86ba1bb9f360674b82))
* configuration error surfacing, per-type timer semaphores, timer read performance ([#27](https://github.com/prosody-events/prosody-cs/issues/27)) ([7015c50](https://github.com/prosody-events/prosody-cs/commit/7015c50457441a71e1dcd3eefc62dca8cd4ffb9a))
* **ffi:** add callback handler pattern with async cancellation ([3e974f3](https://github.com/prosody-events/prosody-cs/commit/3e974f3321d425ccda165dd2f1a0545a8f7a8e03))
* **ffi:** add error handling and runtime modules with cdylib wrapper ([d4d2d67](https://github.com/prosody-events/prosody-cs/commit/d4d2d67ed895c6bfdbf369e3629de3d0e391f5aa))
* **ffi:** add error type conversions and C# exception helper ([095c68f](https://github.com/prosody-events/prosody-cs/commit/095c68fda9f3ea3abb624a8af81455c4c275e4ff))
* **ffi:** add Interoptopus alpha fixes and FFI conversion ([3091fc7](https://github.com/prosody-events/prosody-cs/commit/3091fc71c21d3b1763b5db4715c00fc962f4054f))
* **ffi:** add Makefile build system and configuration types ([09a051f](https://github.com/prosody-events/prosody-cs/commit/09a051fbacc975bfd5dd2b5983ffda530ec58dd0))
* **ffi:** implement OpenTelemetry trace context propagation ([c17aaeb](https://github.com/prosody-events/prosody-cs/commit/c17aaeb342bdd817b537f1629ea6626c32a07f84))
* **ffi:** implement ProsodyClientService and FFI types ([2ce2299](https://github.com/prosody-events/prosody-cs/commit/2ce2299206ce58c0b2d90e06ddb7eb2080b75e89))
* implement IAsyncDisposable on ProsodyClient ([#5](https://github.com/prosody-events/prosody-cs/issues/5)) ([7bb7f51](https://github.com/prosody-events/prosody-cs/commit/7bb7f51390cf80eeab689d3193b958122adb174e))
* persistent deduplication with global cache and Cassandra backend ([#29](https://github.com/prosody-events/prosody-cs/issues/29)) ([8862a0c](https://github.com/prosody-events/prosody-cs/commit/8862a0cbf82cd810dbb934fbb8bc395ff0d4afb5))
* propagate exception messages from C# to Rust ([3b21916](https://github.com/prosody-events/prosody-cs/commit/3b219164312873b47d6948e927eeb2d026766e7e))
* restructure namespaces, Logging updates, builder API changes, DI integration changes and options validation ([#10](https://github.com/prosody-events/prosody-cs/issues/10)) ([fe224ca](https://github.com/prosody-events/prosody-cs/commit/fe224ca8f7120ff0535637f3612d0eca97b12e4b))
* Sentry error monitoring for handler dispatch ([#31](https://github.com/prosody-events/prosody-cs/issues/31)) ([831755b](https://github.com/prosody-events/prosody-cs/commit/831755bf1d26a30a4b54923cdb0163b0ce6308d9))
* shutdown grace period and configurable span relation ([#34](https://github.com/prosody-events/prosody-cs/issues/34)) ([fe120e7](https://github.com/prosody-events/prosody-cs/commit/fe120e7b0772adb2885b10a81cf1af96cc6626a2))


### Bug Fixes

* add CARGO_NET_GIT_FETCH_WITH_CLI globally to all workflows ([c668b90](https://github.com/prosody-events/prosody-cs/commit/c668b90313c6c12e16933b439ba83085820b74a7))
* add jemalloc global allocator and fix broken doc link ([981111d](https://github.com/prosody-events/prosody-cs/commit/981111d5ec222fed9827c2d7504c0b49bb8cc5a5))
* add zlib to cross build container ([6eb8bb6](https://github.com/prosody-events/prosody-cs/commit/6eb8bb604dc852b0af66a5c0b31f29ee645a5280))
* bump prosody ([bb910e3](https://github.com/prosody-events/prosody-cs/commit/bb910e3f3bbb3ccc626d2f5f5b35fec337bea237))
* cache uniffi-cs installation and restore release please manifest ([#8](https://github.com/prosody-events/prosody-cs/issues/8)) ([fc1d753](https://github.com/prosody-events/prosody-cs/commit/fc1d7534438fbb6ffb0712b22d3233b90c68c485))
* compile libz statically ([b725b60](https://github.com/prosody-events/prosody-cs/commit/b725b608d622a18b85b4c7754628447a5df05364))
* correct native library paths in build configuration ([319906d](https://github.com/prosody-events/prosody-cs/commit/319906d616d4be006deeaafce5609175255636cb))
* disable_initial_exec_tls ([985cd5e](https://github.com/prosody-events/prosody-cs/commit/985cd5e210065ae472270b3319c2fd6e8c417838))
* **ffi:** use CancellationToken to fix race condition ([d5ac20d](https://github.com/prosody-events/prosody-cs/commit/d5ac20dbc2f905fdc080c2df4812df3f9282f3f7))
* graceful slab_loader shutdown and remove timer backpressure gaps ([#16](https://github.com/prosody-events/prosody-cs/issues/16)) ([649599b](https://github.com/prosody-events/prosody-cs/commit/649599bac25fec56f555fde9120c8bc5571d4a58))
* install CSharpier globally for uniffi-bindgen-cs auto-formatting ([7e97424](https://github.com/prosody-events/prosody-cs/commit/7e97424130b0d78b3f511f20aaf92be2257d4c90))
* install the right zlib architecture ([4b09193](https://github.com/prosody-events/prosody-cs/commit/4b09193354af4fdd6aa42f647cde173c964bdbb7))
* link zlib in cross ([cd6c30a](https://github.com/prosody-events/prosody-cs/commit/cd6c30ad7f05f700b358f5558a703f557dc836aa))
* namespace the package ([f6c7e44](https://github.com/prosody-events/prosody-cs/commit/f6c7e44454e0693db94318be1a31d03549e5ab7a))
* pass through zlib paths ([f74ca2f](https://github.com/prosody-events/prosody-cs/commit/f74ca2fa8087c90b0882172b8b6c2b99b59ebd4f))
* prevent false OffsetDeleted errors from concurrent loader requests ([#20](https://github.com/prosody-events/prosody-cs/issues/20)) ([4f4188b](https://github.com/prosody-events/prosody-cs/commit/4f4188b4a0e2a5e375ae841b84b13855c2e82e2e))
* release ci ([#14](https://github.com/prosody-events/prosody-cs/issues/14)) ([363e183](https://github.com/prosody-events/prosody-cs/commit/363e183c377fd7f83ee4d5d5873bdefe2215e989))
* remove needless borrow in logging.rs ([9e4b4a2](https://github.com/prosody-events/prosody-cs/commit/9e4b4a219c5ee9a60516356f20fbcad6046a094e))
* support older glibcs ([c08babf](https://github.com/prosody-events/prosody-cs/commit/c08babf5554a3840269d5ad77510ff13dbfdd0ad))
* telemetry event_time uses millisecond precision with Z suffix ([#25](https://github.com/prosody-events/prosody-cs/issues/25)) ([31522fa](https://github.com/prosody-events/prosody-cs/commit/31522facfbaee071b321e6194ad21c0f5ba18a6e))
* test container depenencies ([f8d8dea](https://github.com/prosody-events/prosody-cs/commit/f8d8deacef1e58832c75204cc23dc210cf500d1e))
* tests should use nuget package ([fbf80ad](https://github.com/prosody-events/prosody-cs/commit/fbf80ad4e566c99d9b6397f13a0f0db6420fbba1))
* update prosody ref ([0256b14](https://github.com/prosody-events/prosody-cs/commit/0256b1496f73abf76186d8f0f93a78ea4b678df1))
* use baptiste0928/cargo-install for enterprise allowlist compliance ([7a9d826](https://github.com/prosody-events/prosody-cs/commit/7a9d826aa864f7cfc65c72e9f1f49dc2a8b2c598))
* use environment variables for test configuration ([3d389c7](https://github.com/prosody-events/prosody-cs/commit/3d389c7d14d31af73d9c23ee72e32d2f76e614d6))
* use geekbot username for git credentials ([2be4b33](https://github.com/prosody-events/prosody-cs/commit/2be4b33d072f16947b285aca4ef38b86930116e2))
* use macos-15 runner (macos-13 is retired) ([99aa075](https://github.com/prosody-events/prosody-cs/commit/99aa0752e2986e7d0a22590864d2697b0eb43473))
* use proper target-specific dependency for jemalloc ([f71d72d](https://github.com/prosody-events/prosody-cs/commit/f71d72dac4025b4fb80ad4ce9a7b46b50f51fba6))
* use TEMP_GH_ALL_REPOS_RW for git credentials ([3de206c](https://github.com/prosody-events/prosody-cs/commit/3de206ca2f7f5c7ea4af5acc45d6349c08e00c8e))


### Performance Improvements

* use jemalloc allocator ([11410ac](https://github.com/prosody-events/prosody-cs/commit/11410ac2d016d02b56255529a0aa9d00af30faf8))


### Miscellaneous Chores

* release 0.1.0 ([2d39b26](https://github.com/prosody-events/prosody-cs/commit/2d39b2617b4650edb1ed3b75f7b068e2f2c392a3))
