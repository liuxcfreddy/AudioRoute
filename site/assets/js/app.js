(function () {
    'use strict';

    // Sticky nav + back-to-top + active section highlight
    var navbar = document.getElementById('navbar');
    var backTop = document.getElementById('backTop');
    var menuBtn = document.getElementById('menuBtn');
    var navLinks = document.getElementById('navLinks');
    var navAnchors = Array.prototype.slice.call(document.querySelectorAll('.nav-links a.nav-link'));

    function onScroll() {
        var y = window.scrollY || window.pageYOffset;
        navbar.classList.toggle('scrolled', y > 24);
        backTop.classList.toggle('visible', y > 700);
    }
    window.addEventListener('scroll', onScroll, { passive: true });
    onScroll();

    menuBtn.addEventListener('click', function () {
        var open = navLinks.classList.toggle('open');
        menuBtn.setAttribute('aria-expanded', open ? 'true' : 'false');
    });
    navAnchors.forEach(function (a) {
        a.addEventListener('click', function () {
            navLinks.classList.remove('open');
            menuBtn.setAttribute('aria-expanded', 'false');
        });
    });
    document.addEventListener('keydown', function (e) {
        if (e.key === 'Escape' && navLinks.classList.contains('open')) {
            navLinks.classList.remove('open');
            menuBtn.setAttribute('aria-expanded', 'false');
            menuBtn.focus();
        }
    });

    if ('IntersectionObserver' in window) {
        var sections = navAnchors.map(function (a) { return document.querySelector(a.getAttribute('href')); }).filter(Boolean);
        var spy = new IntersectionObserver(function (entries) {
            entries.forEach(function (entry) {
                if (entry.isIntersecting) {
                    var id = '#' + entry.target.id;
                    navAnchors.forEach(function (a) { a.classList.toggle('active', a.getAttribute('href') === id); });
                }
            });
        }, { rootMargin: '-30% 0px -55% 0px', threshold: 0 });
        sections.forEach(function (s) { spy.observe(s); });
    }

    // Card cursor spotlight
    document.querySelectorAll('.spot').forEach(function (card) {
        card.addEventListener('pointermove', function (e) {
            var r = card.getBoundingClientRect();
            card.style.setProperty('--mx', ((e.clientX - r.left) / r.width * 100).toFixed(1) + '%');
            card.style.setProperty('--my', ((e.clientY - r.top) / r.height * 100).toFixed(1) + '%');
        });
    });

    // Demo: per-app routing
    var demoOutputs = [
        { name: '跟随系统默认', label: '跟随系统默认', cls: 'is-default' },
        { name: '桌面音箱', label: '桌面音箱', cls: '' },
        { name: '头戴式耳机', label: '头戴式耳机', cls: '' },
        { name: '显示器扬声器', label: '显示器扬声器', cls: '' }
    ];
    document.querySelectorAll('.demo-route-btn').forEach(function (btn) {
        btn.addEventListener('click', function () {
            var idx = (parseInt(btn.getAttribute('data-index'), 10) + 1) % demoOutputs.length;
            btn.setAttribute('data-index', String(idx));
            var o = demoOutputs[idx];
            btn.querySelector('.route-label').textContent = o.name;
            btn.classList.toggle('is-default', idx === 0);
        });
    });

    // Demo: global default output roles
    document.querySelectorAll('.default-choice').forEach(function (btn) {
        btn.addEventListener('click', function () {
            document.querySelectorAll('.default-choice').forEach(function (b) { b.classList.remove('active'); });
            btn.classList.add('active');
            var device = btn.getAttribute('data-device');
            document.querySelectorAll('.default-role-value').forEach(function (el) { el.textContent = device; });
        });
    });

    // Demo: microphone switch
    document.querySelectorAll('.demo-mic-btn').forEach(function (btn) {
        btn.addEventListener('click', function () {
            document.querySelectorAll('.demo-mic-btn').forEach(function (b) { b.classList.remove('active'); });
            btn.classList.add('active');
            document.querySelector('.mic-current').textContent = btn.getAttribute('data-mic');
        });
    });

    // Demo: volume sliders and mute buttons
    document.querySelectorAll('.demo-range').forEach(function (range) {
        function paint() {
            range.style.setProperty('--pct', range.value + '%');
            var label = document.querySelector('.vol-value[data-for="' + range.id + '"]');
            if (label) label.textContent = range.value + '%';
        }
        range.addEventListener('input', paint);
        paint();
    });
    document.querySelectorAll('.demo-mute-btn').forEach(function (btn) {
        btn.addEventListener('click', function () {
            var wrap = btn.closest('.vol-card');
            var range = wrap.querySelector('.demo-range');
            var label = wrap.querySelector('.vol-value');
            var muted = btn.classList.toggle('muted');
            range.disabled = muted;
            btn.title = muted ? '取消静音' : '静音';
            btn.setAttribute('aria-label', muted ? '取消静音' : '静音');
            if (!btn.dataset.prevValue) btn.dataset.prevValue = range.value;
            if (muted) {
                range.value = '0';
            } else {
                range.value = btn.dataset.prevValue || '50';
            }
            label.textContent = muted ? '已静音' : (range.value + '%');
            range.style.setProperty('--pct', range.value + '%');
        });
    });

    // Demo: per-app follow default toggle
    var followFixed = false;
    var followBtn = document.getElementById('followBtn');
    followBtn.addEventListener('click', function () {
        followFixed = !followFixed;
        followBtn.classList.toggle('fixed', followFixed);
        document.getElementById('followBadge').classList.toggle('fixed', followFixed);
        document.getElementById('followBadge').textContent = followFixed ? '固定输出' : '系统默认';
        document.getElementById('followBtnText').textContent = followFixed ? '已定向到显示器扬声器' : '✓ 跟随系统默认输出';
        document.getElementById('followTarget').textContent = followFixed ? '点此恢复默认' : '点此固定示意';
    });

    // Gallery tabs
    var gallery = {
        playback: {
            src: 'assets/screenshots/gallery/main-playback-dark.png',
            lightSrc: 'assets/screenshots/gallery/main-playback-light.png',
            alt: 'AudioRoute 播放路由主界面',
            title: '播放路由矩阵',
            desc: '一眼看清每个应用当前从哪台设备发声。矩阵里点选目标输出即可定向，「系统默认」列随时把应用切回跟随 Windows。',
            points: ['按应用设置主输出，音量、静音、实时电平同步', '矩阵列清晰区分「系统默认」与固定输出设备', '目标设备断开自动回退，恢复后自动重应用'],
            note: '实际运行截图 · 深色 / 浅色主题随页面滚动同步 · 尺寸随窗口自适应',
            flyout: false
        },
        mic: {
            src: 'assets/screenshots/gallery/main-microphone-dark.png',
            lightSrc: 'assets/screenshots/gallery/main-microphone-light.png',
            alt: 'AudioRoute 麦克风切换与输入音量界面',
            title: '麦克风切换与输入音量',
            desc: '同时显示 Windows 默认输入与默认通信输入，两枚角色一目了然。点击任一可用麦克风即可双角色同步切换。',
            points: ['默认输入与默认通信输入不一致时如实分别展示', '内置默认麦克风输入音量滑杆与静音控制', '跟随系统默认输入的应用自动跟随'],
            note: '实际运行截图 · 深色 / 浅色主题随页面滚动同步 · 只修改系统默认输入设备',
            flyout: false
        },
        devices: {
            src: 'assets/screenshots/gallery/main-devices-dark.png',
            lightSrc: 'assets/screenshots/gallery/main-devices-light.png',
            alt: 'AudioRoute 设备管理界面',
            title: '设备管理：只整理显示，不动系统',
            desc: '播放与采集设备分组列出在线、已拔出、已禁用和蓝牙状态。隐藏只在 AudioRoute 内生效，不会禁用或修改 Windows 设备本身。',
            points: ['在线播放设备可直接「设为默认」', '隐藏的设备不再占用矩阵与小窗空间', '当前默认设备始终保留在切换入口中'],
            note: '实际运行截图 · 深色 / 浅色主题随页面滚动同步 · 端点状态实时刷新',
            flyout: false
        },
        diagnostics: {
            src: 'assets/screenshots/gallery/main-diagnostics-dark.png',
            lightSrc: 'assets/screenshots/gallery/main-diagnostics-light.png',
            alt: 'AudioRoute 诊断与还原界面',
            title: '诊断与还原：出问题时有据可查',
            desc: '实时探测关键系统接口状态，保留最近 50 条事件。需要排查时可导出脱敏诊断包；需要回退时可一键还原按应用策略。',
            points: ['接口能力、默认输出三角色一致性一眼可查', '导出脱敏诊断包 ZIP（无音频、路径脱敏）', '「还原所有系统修改」只清按应用覆盖，不动默认设备'],
            note: '实际运行截图 · 深色 / 浅色主题随页面滚动同步 · 诊断包完全保存在本机',
            flyout: false
        },
        settings: {
            src: 'assets/screenshots/gallery/main-settings-dark.png',
            lightSrc: 'assets/screenshots/gallery/main-settings-light.png',
            alt: 'AudioRoute 设置页与检查更新卡片',
            title: '设置与手动检查更新',
            desc: '新增「外观」深浅主题切换；自启开关、断连回退、日志级别集中管理；底部「检查更新」手动查询发布更新，按版本类型下载更新包。',
            points: ['设置 → 外观可即时切换深色 / 浅色皮肤', '更新卡片显示当前版本、最新版本与发行说明', '关于区明示 MIT 开源、无遥测、启动检查更新（仅提醒）'],
            note: '实际运行截图 · 深色 / 浅色主题随页面滚动同步 · 仅在启动和手动检查时访问网络',
            flyout: false
        },
        flyout: {
            src: 'assets/screenshots/gallery/flyout-playback-dark.png',
            lightSrc: 'assets/screenshots/gallery/flyout-playback-light.png',
            alt: 'AudioRoute 托盘右下角快控小窗',
            title: '右下角快控小窗：两步之内完成切换',
            desc: '左键托盘图标即呼出紧凑面板。默认输出卡片、应用播放列表、设备选择覆盖层与麦克风页签都在这一张小窗里。',
            points: ['播放 / 麦克风双页签，自动记住上次选择', '默认输出切换卡片 + 总体音量滑杆 + 应用行控制', '失焦自动收回，Esc 逐层关闭，不打断桌面工作流'],
            note: '实际运行截图 · 深色 / 浅色主题随页面滚动同步 · 窗口宽 428 DIP',
            flyout: true
        }
    };

    var tabBtns = Array.prototype.slice.call(document.querySelectorAll('.tab-btn'));
    var galleryImg = document.getElementById('galleryImg');
    var galleryImgLight = document.getElementById('galleryImgLight');
    var shotFrame = document.getElementById('shotFrameLink');
    var pointList = document.getElementById('galleryPoints');
    var currentGalleryKey = 'playback';

    function updateShotLink() {
        var data = gallery[currentGalleryKey];
        if (!data || !shotFrame) return;
        var p = parseFloat(window.getComputedStyle(document.documentElement).getPropertyValue('--p')) || 0;
        shotFrame.href = p >= 0.5 ? data.lightSrc : data.src;
    }

    function setTab(key) {
        var data = gallery[key];
        if (!data) return;
        currentGalleryKey = key;
        tabBtns.forEach(function (btn) {
            var active = btn.getAttribute('data-tab') === key;
            btn.classList.toggle('active', active);
            btn.setAttribute('aria-selected', active ? 'true' : 'false');
        });
        galleryImg.src = data.src;
        galleryImg.alt = data.alt;
        galleryImgLight.src = data.lightSrc;
        updateShotLink();
        shotFrame.classList.toggle('flyout', data.flyout);
        document.getElementById('galleryCount').textContent = String(tabBtns.findIndex(function (b) { return b.getAttribute('data-tab') === key; }) + 1).padStart(2, '0') + ' / 06';
        document.getElementById('galleryTitle').textContent = data.title;
        document.getElementById('galleryDesc').textContent = data.desc;
        document.getElementById('galleryNote').textContent = data.note;
        pointList.innerHTML = '';
        data.points.forEach(function (p) {
            var li = document.createElement('li');
            li.innerHTML = '<svg class="icon"><use href="#i-check"/></svg><span></span>';
            li.querySelector('span').textContent = p;
            pointList.appendChild(li);
        });
    }

    tabBtns.forEach(function (btn, i) {
        btn.addEventListener('click', function () { setTab(btn.getAttribute('data-tab')); });
        btn.addEventListener('keydown', function (e) {
            var next = null;
            if (e.key === 'ArrowRight') next = tabBtns[(i + 1) % tabBtns.length];
            if (e.key === 'ArrowLeft') next = tabBtns[(i - 1 + tabBtns.length) % tabBtns.length];
            if (next) { e.preventDefault(); next.focus(); setTab(next.getAttribute('data-tab')); }
        });
    });
    setTab('playback');
    Object.keys(gallery).forEach(function (key) {
        var dark = new Image();
        dark.src = gallery[key].src;
        var light = new Image();
        light.src = gallery[key].lightSrc;
    });

    // Copy buttons with graceful fallback
    document.querySelectorAll('.copy-btn').forEach(function (btn) {
        btn.addEventListener('click', function () {
            var text = btn.getAttribute('data-copy');
            var targetId = btn.getAttribute('data-copy-target');
            if (targetId) text = document.getElementById(targetId).textContent;
            var done = function () {
                var old = btn.textContent;
                btn.textContent = '已复制 ✓';
                setTimeout(function () { btn.textContent = old; }, 1600);
            };
            if (navigator.clipboard && navigator.clipboard.writeText) {
                navigator.clipboard.writeText(text).then(done).catch(function () {
                    btn.textContent = '请手动复制';
                });
            } else {
                btn.textContent = '请手动复制';
            }
        });
    });

    // Hero download: test GitHub / Gitee reachability + throughput and download from the faster mirror
    (function () {
        var btn = document.getElementById('heroDownloadBtn');
        var label = document.getElementById('heroDownloadLabel');
        if (!btn || !label) return;

        var originalLabel = label.textContent;
        var downloadUrls = {
            github: 'https://github.com/liuxcfreddy/AudioRoute/releases/download/v0.4.4/AudioRoute-0.4.4-x64.msi',
            gitee: 'https://gitee.com/liuxcfreddy/AudioRoute/releases/download/v0.4.4/AudioRoute-0.4.4-x64.msi'
        };
        var probeUrls = {
            github: 'https://api.github.com/repos/liuxcfreddy/AudioRoute/releases/tags/v0.4.4',
            gitee: 'https://gitee.com/api/v5/repos/liuxcfreddy/AudioRoute/releases/tags/v0.4.4'
        };
        var busy = false;

        function probe(name) {
            var ctrl = typeof AbortController === 'function' ? new AbortController() : null;
            var timer = ctrl ? setTimeout(function () { ctrl.abort(); }, 3600) : null;
            var started = performance.now();
            var sep = probeUrls[name].indexOf('?') === -1 ? '?' : '&';
            return fetch(probeUrls[name] + sep + 't=' + Date.now(), {
                cache: 'no-store',
                signal: ctrl ? ctrl.signal : undefined
            }).then(function (res) {
                if (!res.ok) throw new Error('HTTP ' + res.status);
                return res.arrayBuffer();
            }).then(function (buf) {
                var elapsed = Math.max(performance.now() - started, 1);
                return { name: name, ok: buf.byteLength > 0, bps: buf.byteLength * 1000 / elapsed };
            }).catch(function () {
                return { name: name, ok: false, bps: -1 };
            }).finally(function () {
                if (timer) clearTimeout(timer);
            });
        }

        function triggerDownload(url) {
            var a = document.createElement('a');
            a.href = url;
            a.download = 'AudioRoute-0.4.4-x64.msi';
            a.rel = 'noopener';
            a.style.display = 'none';
            document.body.appendChild(a);
            a.click();
            setTimeout(function () { a.remove(); }, 1500);
        }

        btn.addEventListener('click', function (event) {
            event.preventDefault();
            if (busy) return;
            busy = true;
            btn.setAttribute('aria-busy', 'true');
            label.textContent = '正在测试 GitHub / Gitee 线路速度…';

            Promise.all([probe('github'), probe('gitee')]).then(function (results) {
                var gh = results[0];
                var gt = results[1];
                var chosen = 'github';
                if (gh.ok && gt.ok) chosen = gt.bps > gh.bps ? 'gitee' : 'github';
                else if (!gh.ok && gt.ok) chosen = 'gitee';

                var sourceLabel = chosen === 'gitee' ? 'Gitee 镜像' : 'GitHub';
                var speedNote = '';
                if (gh.ok && gt.ok) speedNote = '（测速更快）';
                else if (!gh.ok && gt.ok) speedNote = '（GitHub 不可达）';
                else if (gh.ok && !gt.ok) speedNote = '（Gitee 不可达）';
                else speedNote = '（测速失败，默认 GitHub）';

                label.textContent = '正在从 ' + sourceLabel + ' 下载安装包' + speedNote + '…';
                triggerDownload(downloadUrls[chosen]);

                setTimeout(function () {
                    label.textContent = originalLabel;
                    btn.removeAttribute('aria-busy');
                    busy = false;
                }, 3200);
            });
        });
    })();

    // Scroll-driven theme transition: starts when #showcase reaches the top of the viewport
    (function () {
        var showcase = document.getElementById('showcase');
        if (!showcase) return;
        var ticking = false;

        function updateThemeProgress() {
            ticking = false;
            var top = showcase.getBoundingClientRect().top + window.scrollY;
            var range = Math.max(200, Math.min(320, window.innerHeight * 0.34));
            var progress = (window.scrollY - top) / range;
            progress = Math.max(0, Math.min(1, progress));
            document.documentElement.style.setProperty('--p', progress.toFixed(4));
            updateShotLink();
        }

        function requestUpdate() {
            if (ticking) return;
            ticking = true;
            if (window.requestAnimationFrame) requestAnimationFrame(updateThemeProgress);
            else updateThemeProgress();
        }

        window.addEventListener('scroll', requestUpdate, { passive: true });
        window.addEventListener('resize', requestUpdate);
        window.addEventListener('load', requestUpdate);
        updateThemeProgress();
    })();

    // Hero depth-swap animation: main window starts on top; scrolling lifts it, sinks the flyout, then swaps depth
    (function () {
        var visual = document.querySelector('.hero-visual');
        var mainWindow = document.querySelector('.hero-window');
        var flyout = document.querySelector('.flyout-float');
        if (!visual || !mainWindow || !flyout) return;
        if (window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches) return;

        var ticking = false;

        function clamp01(v) { return Math.max(0, Math.min(1, v)); }
        function ease(t) { t = clamp01(t); return t * t * (3 - 2 * t); }
        function segment(p, start, end) { return ease((p - start) / (end - start)); }

        function updateHeroSwap() {
            ticking = false;
            var desktop = !window.matchMedia || window.matchMedia('(min-width: 1121px)').matches;
            var range = desktop ? 420 : 190;
            var progress = clamp01((window.scrollY || window.pageYOffset) / range);

            // 1) Separate vertically: main window rises, flyout sinks (still main in front)
            var sepIn = segment(progress, 0.0, 0.28);
            var sepOut = segment(progress, 0.60, 1.0);
            var sep = sepIn * (1 - sepOut);

            // 2) Swap depth: the rear flyout moves forward (+Z), the front main window moves back (-Z)
            var depth = segment(progress, 0.28, 0.60);

            // 3) The final segment returns both to their original X/Y coordinates with layers swapped
            visual.style.setProperty('--sep', sep.toFixed(4));
            visual.style.setProperty('--depth', depth.toFixed(4));

            var flyoutOnTop = depth >= 0.42;
            flyout.style.zIndex = flyoutOnTop ? '7' : '3';
            mainWindow.style.zIndex = flyoutOnTop ? '4' : '5';
        }

        function requestHeroSwapUpdate() {
            if (ticking) return;
            ticking = true;
            if (window.requestAnimationFrame) requestAnimationFrame(updateHeroSwap);
            else updateHeroSwap();
        }

        window.addEventListener('scroll', requestHeroSwapUpdate, { passive: true });
        window.addEventListener('resize', requestHeroSwapUpdate);
        window.addEventListener('load', requestHeroSwapUpdate);
        updateHeroSwap();
    })();
})();
