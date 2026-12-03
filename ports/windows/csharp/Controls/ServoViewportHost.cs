// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at http://mozilla.org/MPL/2.0/.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.UI.Dispatching;
using Servo.Embedding;
using ServoBrowser.WinUI.Models;

namespace ServoBrowser.WinUI.Controls
{
    public sealed unsafe class ServoViewportHost : IDisposable
    {
        private delegate nint WndProcDelegate(nint hwnd, uint msg, nint wParam, nint lParam);

        private const string WindowClassName = "ServoWinUIChildViewport";
        private const string CompatPolyfillScript = @"
(function() {
  if (typeof window === 'undefined') return;
  if (typeof window.SVGAnimatedString === 'undefined') {
    function SVGAnimatedString(el) { this._el = el; }
    Object.defineProperty(SVGAnimatedString.prototype, 'baseVal', {
      get: function() { return this._el ? (this._el.getAttribute('class') || '') : ''; },
      set: function(v) { if (this._el) this._el.setAttribute('class', String(v)); }
    });
    Object.defineProperty(SVGAnimatedString.prototype, 'animVal', {
      get: function() { return this.baseVal; }
    });
    window.SVGAnimatedString = SVGAnimatedString;
    if (typeof window.SVGElement !== 'undefined' && !('className' in window.SVGElement.prototype)) {
      Object.defineProperty(window.SVGElement.prototype, 'className', {
        configurable: true,
        get: function() { return new SVGAnimatedString(this); }
      });
    }
  }
  if (typeof window.MediaSource === 'undefined') {
    function DummyMediaSource() { this.sourceBuffers = []; this.activeSourceBuffers = []; this.readyState = 'closed'; }
    DummyMediaSource.isTypeSupported = function() { return false; };
    DummyMediaSource.prototype.addSourceBuffer = function() { throw new DOMException('Not supported', 'NotSupportedError'); };
    window.MediaSource = DummyMediaSource;
  } else {
    // Servo's MSE backend currently pushes all tracks into a single stream, which stalls
    // multi-track fMP4 (Instagram Reels / YouTube); force progressive MP4 fallback.
    try { window.MediaSource.isTypeSupported = function() { return false; }; } catch (e) {}
  }
  if (typeof window.WebKitMediaSource !== 'undefined') {
    try { window.WebKitMediaSource.isTypeSupported = function() { return false; }; } catch (e) {}
  }
  (function installShadyCssTrap() {
    var noop = function() {};
    var emptyStr = function() { return ''; };
    function setupShadyCSS(obj) {
      if (!obj || typeof obj !== 'object') obj = {};
      if (typeof obj.prepareTemplate !== 'function') obj.prepareTemplate = noop;
      if (typeof obj.prepareTemplateStyles !== 'function') obj.prepareTemplateStyles = noop;
      if (typeof obj.prepareTemplateDom !== 'function') obj.prepareTemplateDom = noop;
      if (typeof obj.styleElement !== 'function') obj.styleElement = noop;
      if (typeof obj.styleSubtree !== 'function') obj.styleSubtree = noop;
      if (typeof obj.styleDocument !== 'function') obj.styleDocument = noop;
      if (typeof obj.getComputedStyleValue !== 'function') {
        obj.getComputedStyleValue = function(el, prop) {
          try { return getComputedStyle(el).getPropertyValue(prop); } catch (e) { return emptyStr(); }
        };
      }
      if (typeof obj.flush !== 'function') obj.flush = noop;
      if (typeof obj.flushCustomStyles !== 'function') obj.flushCustomStyles = noop;
      if (obj.nativeShadow === undefined) obj.nativeShadow = true;
      if (obj.nativeCss === undefined) obj.nativeCss = true;
      if (!obj.ScopingShim) {
        obj.ScopingShim = {
          prepareTemplate: noop, prepareTemplateStyles: noop, prepareTemplateDom: noop,
          styleElement: noop, styleSubtree: noop, styleDocument: noop,
          flush: noop, flushCustomStyles: noop, getComputedStyleValue: emptyStr
        };
      }
      if (!obj.CustomStyleInterface) {
        obj.CustomStyleInterface = { addCustomStyle: noop };
      }
      return obj;
    }
    if (!window.__shadycss_trap_installed) {
      window.__shadycss_trap_installed = true;
      var _currentShady = setupShadyCSS(window.ShadyCSS || {});
      try {
        Object.defineProperty(window, 'ShadyCSS', {
          configurable: true, enumerable: true,
          get: function() { return _currentShady; },
          set: function(val) { _currentShady = setupShadyCSS(val); }
        });
      } catch (e) { window.ShadyCSS = _currentShady; }
    }
    if (typeof window.customElements !== 'undefined' && !window.customElements.polyfillWrapFlushCallback) {
      window.customElements.polyfillWrapFlushCallback = function(fn) { fn(); };
    }
  })();
  if (typeof Element !== 'undefined') {
    Element.prototype.animate = function(keyframes, options) {
      var el = this;
      var duration = typeof options === 'number' ? options : (options && typeof options.duration === 'number' ? options.duration : 300);
      var delay = options && typeof options.delay === 'number' ? options.delay : 0;
      var easing = (options && options.easing) || 'ease';
      var fill = (options && options.fill) || 'none';
      var firstFrame = null;
      var lastFrame = null;
      try {
        if (Array.isArray(keyframes) && keyframes.length > 0) {
          firstFrame = keyframes[0];
          lastFrame = keyframes[keyframes.length - 1];
        } else if (keyframes && typeof keyframes === 'object') {
          firstFrame = {};
          lastFrame = {};
          var keys = Object.keys(keyframes);
          for (var i = 0; i < keys.length; i++) {
            var k = keys[i];
            if (k === 'offset' || k === 'easing' || k === 'composite') continue;
            var v = keyframes[k];
            if (Array.isArray(v) && v.length > 0) {
              firstFrame[k] = v[0];
              lastFrame[k] = v[v.length - 1];
            } else if (v !== undefined) {
              lastFrame[k] = v;
            }
          }
        }
      } catch (e) {}
      var applyFrame = function(frame) {
        if (!frame || typeof frame !== 'object') return;
        var props = Object.keys(frame);
        for (var j = 0; j < props.length; j++) {
          var p = props[j];
          if (p === 'offset' || p === 'easing' || p === 'composite') continue;
          try { el.style[p] = String(frame[p]); } catch (e) {}
        }
      };
      var state = 'running';
      var listeners = {};
      var resolveFinished;
      var finishedPromise = new Promise(function(res) { resolveFinished = res; });
      var animObj = {
        finished: finishedPromise,
        ready: Promise.resolve(),
        get playState() { return state; },
        cancel: function() { state = 'idle'; if (animObj.oncancel) animObj.oncancel({}); resolveFinished(animObj); },
        finish: function() { state = 'finished'; applyFrame(lastFrame); if (animObj.onfinish) animObj.onfinish({}); resolveFinished(animObj); },
        pause: function() { state = 'paused'; },
        play: function() { state = 'running'; },
        reverse: function() {},
        addEventListener: function(t, fn) { (listeners[t] = listeners[t] || []).push(fn); },
        removeEventListener: function(t, fn) { if (listeners[t]) listeners[t] = listeners[t].filter(function(f) { return f !== fn; }); },
        onfinish: null,
        oncancel: null
      };
      if (firstFrame && duration > 0) applyFrame(firstFrame);
      var totalMs = Math.max(0, duration + delay);
      var startRun = function() {
        if (state !== 'running') return;
        if (duration > 0 && lastFrame) {
          try {
            el.style.transition = 'all ' + duration + 'ms ' + easing + (delay > 0 ? ' ' + delay + 'ms' : '');
          } catch (e) {}
        }
        applyFrame(lastFrame);
        setTimeout(function() {
          if (state === 'idle') return;
          state = 'finished';
          if (fill === 'none' && duration > 0) {
            try { el.style.transition = ''; } catch (e) {}
          }
          if (typeof animObj.onfinish === 'function') { try { animObj.onfinish({}); } catch (e) {} }
          if (listeners.finish) {
            for (var m = 0; m < listeners.finish.length; m++) { try { listeners.finish[m]({}); } catch (e) {} }
          }
          resolveFinished(animObj);
        }, totalMs);
      };
      if (typeof requestAnimationFrame === 'function') {
        requestAnimationFrame(function() { requestAnimationFrame(startRun); });
      } else {
        setTimeout(startRun, 16);
      }
      return animObj;
    };
  }
  if (typeof Element !== 'undefined' && !Element.prototype.getAnimations) {
    Element.prototype.getAnimations = function() { return []; };
  }
  if (typeof Document !== 'undefined' && !Document.prototype.getAnimations) {
    Document.prototype.getAnimations = function() { return []; };
  }
  if (typeof Element !== 'undefined' && !Element.prototype.checkVisibility) {
    Element.prototype.checkVisibility = function() {
      return !!(this.offsetWidth || this.offsetHeight || this.getClientRects().length);
    };
  }
  if (typeof HTMLMediaElement !== 'undefined' && HTMLMediaElement.prototype.play) {
    var origPlay = HTMLMediaElement.prototype.play;
    HTMLMediaElement.prototype.play = function() {
      try {
        var p = origPlay.apply(this, arguments);
        if (p && typeof p.catch === 'function') {
          return p.catch(function(err) {
            if (err && err.name === 'NotSupportedError') {
              return Promise.reject(new DOMException(err.message || 'Autoplay blocked', 'NotAllowedError'));
            }
            return Promise.reject(err);
          });
        }
        return p;
      } catch (e) {
        return Promise.reject(e);
      }
    };
  }
  // CSS Scroll Anchoring polyfill strictly scoped to Instagram DM threads (/direct/t/)
  // so prepending older messages or sending a text never catapults the viewport upward.
  (function initDmScrollAnchor() {
    var scroller = null;
    var prevScrollHeight = 0;
    var prevDistFromBottom = 0;
    var rafPending = false;
    var justSentUntil = 0;

    function isDmThread() {
      return location.hostname.indexOf('instagram.com') !== -1 &&
             location.pathname.indexOf('/direct/t/') === 0;
    }

    function findScroller() {
      if (scroller && scroller.isConnected && scroller.scrollHeight > scroller.clientHeight + 20) {
        return scroller;
      }
      var main = document.querySelector('[role=main]') || document.body;
      if (!main) return null;
      var divs = main.querySelectorAll('div');
      var best = null;
      var bestArea = 0;
      for (var i = 0; i < divs.length; i++) {
        var d = divs[i];
        if (d.scrollHeight > d.clientHeight + 20 && d.clientHeight > 200) {
          var oy = getComputedStyle(d).overflowY;
          if (oy === 'auto' || oy === 'scroll') {
            var area = d.clientWidth * d.clientHeight;
            if (area > bestArea) { bestArea = area; best = d; }
          }
        }
      }
      if (best && best !== scroller) {
        scroller = best;
        prevScrollHeight = scroller.scrollHeight;
        prevDistFromBottom = getDistFromBottom(scroller);
        scroller.addEventListener('scroll', function() {
          // Only update anchor distance on user scrolls, not layout-shift scroll events
          // triggered when scrollHeight changes before anchorScroll runs.
          if (scroller.scrollHeight === prevScrollHeight) {
            prevDistFromBottom = getDistFromBottom(scroller);
          }
        }, { passive: true });
      }
      return scroller;
    }

    function isColReverse(el) {
      return getComputedStyle(el).flexDirection === 'column-reverse';
    }

    function getDistFromBottom(el) {
      if (isColReverse(el)) {
        return Math.abs(el.scrollTop);
      }
      return Math.max(0, el.scrollHeight - el.clientHeight - el.scrollTop);
    }

    function anchorScroll() {
      rafPending = false;
      if (!isDmThread()) return;
      var el = findScroller();
      if (!el) return;
      var sh = el.scrollHeight;
      var ch = el.clientHeight;
      if (sh !== prevScrollHeight || Date.now() < justSentUntil) {
        var maxScroll = Math.max(0, sh - ch);
        if (prevDistFromBottom < 120 || Date.now() < justSentUntil) {
          el.scrollTop = isColReverse(el) ? 0 : maxScroll;
        } else if (sh > prevScrollHeight) {
          el.scrollTop = isColReverse(el) ? -Math.min(maxScroll, prevDistFromBottom) : Math.max(0, maxScroll - prevDistFromBottom);
        }
        prevScrollHeight = sh;
        prevDistFromBottom = getDistFromBottom(el);
      }
    }

    document.addEventListener('keydown', function(e) {
      if (e.key === 'Enter' && !e.shiftKey && isDmThread()) {
        justSentUntil = Date.now() + 2000;
        prevDistFromBottom = 0;
      }
    }, true);

    var obs = new MutationObserver(function() {
      if (!isDmThread() || rafPending) return;
      rafPending = true;
      requestAnimationFrame(anchorScroll);
    });

    function attach() {
      if (document.body) {
        obs.observe(document.body, { childList: true, subtree: true });
      } else {
        setTimeout(attach, 200);
      }
    }
    attach();
  })();
  if (location.hostname === 'github.com') {
    (function injectGhGridFix() {
      var addCss = function() {
        if (!document.head || document.getElementById('servo-gh-grid-fix')) return;
        var st = document.createElement('style');
        st.id = 'servo-gh-grid-fix';
        st.textContent = '[class*=ProductUI__surface] > *, [class*=FeatureGridVisual__content] { min-width: 0 !important; max-width: 100% !important; } [class*=FeatureGridVisual__image] { max-width: 100% !important; width: 100% !important; height: auto !important; object-position: 0% 0% !important; }';
        document.head.appendChild(st);
      };
      if (document.head) addCss();
      else document.addEventListener('DOMContentLoaded', addCss, { once: true });
    })();
  }
  (function setupScrollRevealFallback() {
    if (typeof IntersectionObserver !== 'function') return;
    var observed = typeof WeakSet === 'function' ? new WeakSet() : null;
    function shouldReveal(el) {
      if (!el || el.nodeType !== 1) return false;
      if (el.hasAttribute('hidden') || el.getAttribute('aria-hidden') === 'true') return false;
      var role = el.getAttribute('role');
      if (role === 'tooltip' || role === 'menu' || role === 'dialog') return false;
      var cs = getComputedStyle(el);
      if (cs.opacity !== '0' || cs.display === 'none' || cs.visibility === 'hidden') return false;
      var cls = typeof el.className === 'string' ? el.className : '';
      return el.style.opacity === '0' ||
        (cs.animationName && cs.animationName !== 'none') ||
        (cs.transitionProperty && cs.transitionProperty !== 'none' && cs.transitionProperty !== 'all') ||
        /Intro__|Primer_Brand__|reveal|fade|animate/i.test(cls) ||
        el.hasAttribute('data-aos');
    }
    function revealIfStuck(el) {
      setTimeout(function() {
        try {
          if (!el.isConnected) return;
          var cs = getComputedStyle(el);
          if (cs.opacity === '0' && cs.display !== 'none' && cs.visibility !== 'hidden') {
            if (!el.style.transition) el.style.transition = 'opacity 0.25s ease-out';
            el.style.opacity = '1';
          }
        } catch (e) {}
      }, 350);
    }
    var io = new IntersectionObserver(function(entries) {
      for (var i = 0; i < entries.length; i++) {
        if (entries[i].isIntersecting) {
          var target = entries[i].target;
          io.unobserve(target);
          revealIfStuck(target);
        }
      }
    }, { threshold: 0.01 });
    function scan(root) {
      try {
        var list = (root || document).querySelectorAll('[style*=opacity], [class*=Intro__], [class*=Primer_Brand__], [data-aos], [class*=reveal], [class*=fade]');
        for (var i = 0; i < list.length; i++) {
          var el = list[i];
          if (observed && observed.has(el)) continue;
          if (shouldReveal(el)) {
            if (observed) observed.add(el);
            io.observe(el);
          }
        }
      } catch (e) {}
    }
    var scanPending = false;
    function scheduleScan() {
      if (scanPending) return;
      scanPending = true;
      requestAnimationFrame(function() {
        scanPending = false;
        scan(document);
      });
    }
    if (document.readyState === 'loading') {
      document.addEventListener('DOMContentLoaded', scheduleScan, { once: true });
    } else {
      scheduleScan();
    }
    var mo = new MutationObserver(scheduleScan);
    function attachMo() {
      if (document.body) {
        mo.observe(document.body, { childList: true, subtree: true });
        scheduleScan();
      } else {
        setTimeout(attachMo, 200);
      }
    }
    attachMo();
  })();
})();
";
        private const uint WS_POPUP = 0x80000000u;
        private const uint WS_VISIBLE = 0x10000000u;
        private const uint WS_CLIPCHILDREN = 0x02000000u;
        private const uint WS_CLIPSIBLINGS = 0x04000000u;
        private const uint WS_EX_TOOLWINDOW = 0x00000080;
        private const uint WS_EX_NOACTIVATE = 0x08000000;

        private const uint WM_DESTROY = 0x0002;
        private const uint WM_PAINT = 0x000F;
        private const uint WM_SETFOCUS = 0x0007;
        private const uint WM_KILLFOCUS = 0x0008;
        private const uint WM_ERASEBKGND = 0x0014;
        private const uint WM_MOUSEACTIVATE = 0x0021;
        private const int MA_NOACTIVATE = 3;
        private const uint WM_KEYDOWN = 0x0100;
        private const uint WM_KEYUP = 0x0101;
        private const uint WM_CHAR = 0x0102;
        private const uint WM_MOUSEMOVE = 0x0200;
        private const uint WM_LBUTTONDOWN = 0x0201;
        private const uint WM_LBUTTONUP = 0x0202;
        private const uint WM_RBUTTONDOWN = 0x0204;
        private const uint WM_RBUTTONUP = 0x0205;
        private const uint WM_MBUTTONDOWN = 0x0207;
        private const uint WM_MBUTTONUP = 0x0208;
        private const uint WM_MOUSEWHEEL = 0x020A;
        private const uint WM_MOUSEHWHEEL = 0x020E;
        private const uint WM_MOUSELEAVE = 0x02A3;

        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const uint SWP_HIDEWINDOW = 0x0080;

        private static bool s_classRegistered;
        private static readonly WndProcDelegate s_wndProc = StaticWndProc;
        private static readonly Dictionary<nint, ServoViewportHost> s_hosts = new();

        private readonly DispatcherQueue _dispatcher;
        private readonly TabSession _session;
        private readonly GCHandle _selfHandle;
        private nint _hwnd;
        private nint _webview;
        private bool _visible;
        private bool _loggedFirstPaint;
        private bool _trackingMouseLeave;
        private uint _width = 800;
        private uint _height = 600;
        private float _scale = 1.0f;
        private bool _disposed;

        public event Action<TabSession, int>? LoadStatusChanged;
        public event Action<TabSession, string>? UrlChanged;
        public event Action<TabSession, string>? TitleChanged;
        public event Action<TabSession, bool>? AnimatingChanged;
        public event Action<TabSession, int, int>? FindResultReceived;
        public event Action<TabSession, string>? AlertRequested;
        public event Action<nint>? NewTabRequested;
        public event Action<TabSession, string>? StatusTextChanged;
        public event Action? ViewportClicked;
        public event Action<string, int, Action<bool>>? PermissionRequested;
        public event Action<float>? ZoomDeltaRequested;

        public ServoViewportHost(nint parentHwnd, DispatcherQueue dispatcher, TabSession session, string initialUrl, float scale, nint newWebViewRequest = default)
        {
            _dispatcher = dispatcher;
            _session = session;
            _scale = Math.Max(1.0f, scale);
            _selfHandle = GCHandle.Alloc(this);

            EnsureWindowClassRegistered();
            nint hInstance = GetModuleHandleW(null);
            // Owned borderless WS_POPUP sits cleanly above WinUI 3's DirectComposition
            // DesktopChildSiteBridge surface without Z-order occlusion.
            // WS_EX_NOACTIVATE keeps MainWindow active so Windows DWM Mica Alt stays enabled.
            _hwnd = CreateWindowExW(
                WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE,
                WindowClassName,
                string.Empty,
                WS_POPUP | WS_CLIPCHILDREN | WS_CLIPSIBLINGS,
                0, 0, (int)_width, (int)_height,
                parentHwnd,
                nint.Zero,
                hInstance,
                nint.Zero);

            if (_hwnd != nint.Zero)
            {
                s_hosts[_hwnd] = this;
                _session.ChildHwnd = _hwnd;
                CreateWebView(hInstance, initialUrl, newWebViewRequest);
            }
            else if (newWebViewRequest != nint.Zero)
            {
                ServoCapi.servo_create_new_webview_request_free(newWebViewRequest);
            }
        }

        public nint Hwnd => _hwnd;
        public nint WebView => _webview;
        public TabSession Session => _session;

        public void SendKeyEvent(int keyEventType, string key, string code, uint modifiers, bool repeat)
        {
            if (_webview != nint.Zero && !string.IsNullOrEmpty(key))
            {
                ServoCapi.servo_webview_notify_key_event(_webview, keyEventType, key, code, 0, modifiers, repeat, false);
            }
        }

        private void CreateWebView(nint hInstance, string initialUrl, nint newWebViewRequest)
        {
            nint servo = App.ServoHandle;
            if (servo == nint.Zero || _hwnd == nint.Zero)
            {
                if (newWebViewRequest != nint.Zero)
                {
                    ServoCapi.servo_create_new_webview_request_free(newWebViewRequest);
                }
                return;
            }

            nint ctx = ServoCapi.servo_rendering_context_create_windows_hwnd((void*)_hwnd, (void*)hInstance, _width, _height);
            if (ctx == nint.Zero)
            {
                Services.CrashTelemetryService.Log("[ERR] servo_rendering_context_create_windows_hwnd returned null");
                if (newWebViewRequest != nint.Zero)
                {
                    ServoCapi.servo_create_new_webview_request_free(newWebViewRequest);
                }
                return;
            }

            nint builder = newWebViewRequest != nint.Zero
                ? ServoCapi.servo_create_new_webview_builder_create(newWebViewRequest, ctx)
                : ServoCapi.servo_webview_builder_create(servo, ctx);
            // Ownership of ctx transferred to builder (GEMINI.md invariant #3).
            ctx = nint.Zero;
            if (builder == nint.Zero)
            {
                Services.CrashTelemetryService.Log("[ERR] webview_builder_create returned null");
                return;
            }

            if (newWebViewRequest == nint.Zero)
            {
                ServoCapi.servo_webview_builder_set_url(builder, initialUrl);
            }
            ServoCapi.servo_webview_builder_set_hidpi_scale_factor(builder, _scale);

            if (_session.IsPrivate)
            {
                nint privateCtx = ServoCapi.servo_request_context_create();
                if (privateCtx != nint.Zero)
                {
                    if (ServoCapi.servo_webview_builder_set_request_context(builder, privateCtx) != 0)
                    {
                        ServoCapi.servo_request_context_free(privateCtx);
                    }
                }
            }

            // Inject standards-compliant Web API polyfills (SVGAnimatedString, MediaSource fallback, ShadyCSS).
            nint ucm = ServoCapi.servo_user_content_manager_create(servo);
            if (ucm != nint.Zero)
            {
                nint script = ServoCapi.servo_user_script_create(CompatPolyfillScript, nint.Zero);
                if (script != nint.Zero)
                {
                    ServoCapi.servo_user_content_manager_add_script(ucm, script);
                    ServoCapi.servo_user_script_free(script);
                }
                if (ServoCapi.servo_webview_builder_set_user_content_manager(builder, ucm) != 0)
                {
                    ServoCapi.servo_user_content_manager_free(ucm);
                }
            }

            var del = new ServoCapi.ServoWebViewDelegate
            {
                StructSize = (uint)Marshal.SizeOf<ServoCapi.ServoWebViewDelegate>(),
                Reserved = 0,
                UserData = GCHandle.ToIntPtr(_selfHandle),
                NotifyLoadStatusChanged = (nint)(delegate* unmanaged[Cdecl]<nint, int, nint, void>)&OnLoadStatusChanged,
                NotifyUrlChanged = (nint)(delegate* unmanaged[Cdecl]<nint, byte*, nint, void>)&OnUrlChanged,
                NotifyPageTitleChanged = (nint)(delegate* unmanaged[Cdecl]<nint, byte*, nint, void>)&OnTitleChanged,
                NotifyNewFrameReady = (nint)(delegate* unmanaged[Cdecl]<nint, nint, void>)&OnNewFrameReady,
                NotifyLoadError = (nint)(delegate* unmanaged[Cdecl]<nint, int, byte*, nint, void>)&OnLoadError,
                NotifyStatusTextChanged = (nint)(delegate* unmanaged[Cdecl]<nint, byte*, nint, void>)&OnStatusTextChanged,
                ShowConsoleMessage = (nint)(delegate* unmanaged[Cdecl]<nint, int, byte*, nint, void>)&OnConsoleMessage,
                NotifyAnimatingChanged = (nint)(delegate* unmanaged[Cdecl]<nint, byte, nint, void>)&OnAnimatingChanged,
                NotifyCrashed = (nint)(delegate* unmanaged[Cdecl]<nint, byte*, byte*, nint, void>)&OnWebViewCrashed,
                OnFindResult = (nint)(delegate* unmanaged[Cdecl]<nint, int, int, nint, nint, void>)&OnFindResult,
                ShowAlertDialog = (nint)(delegate* unmanaged[Cdecl]<nint, byte*, nint, nint, void>)&OnShowAlertDialog,
                RequestPermission = (nint)(delegate* unmanaged[Cdecl]<nint, byte*, int, nint, nint, void>)&OnRequestPermission,
                RequestCreateNew = (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, byte>)&OnRequestCreateNew,
            };
            ServoCapi.servo_webview_builder_set_delegate(builder, del);

            _webview = ServoCapi.servo_webview_builder_build(builder);
            _session.WebView = _webview;
            Services.CrashTelemetryService.Log($"CreateWebView hwnd=0x{_hwnd:X} webview=0x{_webview:X} url={initialUrl}");
        }

        public void SetBounds(int x, int y, int width, int height, float scale, bool visible)
        {
            if (_hwnd == nint.Zero || _disposed)
            {
                return;
            }

            uint newWidth = (uint)Math.Max(1, width);
            uint newHeight = (uint)Math.Max(1, height);
            float newScale = Math.Max(1.0f, scale);
            bool sizeChanged = newWidth != _width || newHeight != _height;
            bool scaleChanged = Math.Abs(newScale - _scale) > 0.001f;

            _visible = visible;
            _width = newWidth;
            _height = newHeight;
            _scale = newScale;

            // Place at HWND_TOP (without SWP_NOZORDER) so the native child viewport
            // sits above WinUI 3's DesktopChildSiteBridge HWND in the Z-order.
            uint flags = SWP_NOACTIVATE | (visible ? SWP_SHOWWINDOW : SWP_HIDEWINDOW);
            SetWindowPos(_hwnd, nint.Zero, x, y, (int)_width, (int)_height, flags);

            if (_webview != nint.Zero)
            {
                if (scaleChanged)
                {
                    ServoCapi.servo_webview_set_hidpi_scale_factor(_webview, _scale);
                }
                if (sizeChanged)
                {
                    ServoCapi.servo_webview_resize(_webview, _width, _height);
                }
                if (visible)
                {
                    ServoCapi.servo_webview_show(_webview);
                    if (sizeChanged) InvalidateRect(_hwnd, nint.Zero, false);
                }
                else
                {
                    ServoCapi.servo_webview_hide(_webview);
                }
            }
        }

        public void Load(string url)
        {
            if (_webview != nint.Zero)
            {
                ServoCapi.servo_webview_load(_webview, url);
            }
        }

        public void GoBack() { if (_webview != nint.Zero) ServoCapi.servo_webview_go_back(_webview, 1); }
        public void GoForward() { if (_webview != nint.Zero) ServoCapi.servo_webview_go_forward(_webview, 1); }
        public void Reload() { if (_webview != nint.Zero) ServoCapi.servo_webview_reload(_webview); }
        public void Stop() { if (_webview != nint.Zero) ServoCapi.servo_webview_stop(_webview); }
        public void SetZoom(float zoom) { if (_webview != nint.Zero) ServoCapi.servo_webview_set_page_zoom(_webview, zoom); }
        public float GetZoom() => _webview != nint.Zero ? ServoCapi.servo_webview_page_zoom(_webview) : 1.0f;
        public void NotifyTheme(bool isDark)
        {
            if (_webview != nint.Zero)
            {
                ServoCapi.servo_webview_notify_theme_change(_webview, isDark ? ServoCapi.SERVO_THEME_DARK : ServoCapi.SERVO_THEME_LIGHT);
            }
        }

        public void PrintPage()
        {
            if (_webview == nint.Zero) return;
            ServoCapi.servo_webview_evaluate_javascript(_webview, "window.print()", nint.Zero, nint.Zero);
        }

        public void EvaluateAndShowSource(Action<string> onSource)
        {
            if (_webview == nint.Zero) return;
            _pendingSourceCallback = onSource;
            ServoCapi.servo_webview_evaluate_javascript(
                _webview,
                "document.documentElement ? document.documentElement.outerHTML : ''",
                (nint)(delegate* unmanaged[Cdecl]<byte*, byte*, nint, void>)&OnSourceEvalResult,
                GCHandle.ToIntPtr(_selfHandle));
        }

        private Action<string>? _pendingSourceCallback;

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
        private static void OnSourceEvalResult(byte* resultJsonPtr, byte* errorPtr, nint userData)
        {
            if (TryGetHost(userData, out var host) && host._pendingSourceCallback != null)
            {
                string raw = PtrToUtf8(resultJsonPtr);
                var cb = host._pendingSourceCallback;
                host._pendingSourceCallback = null;
                host._dispatcher.TryEnqueue(() => cb(raw));
            }
        }

        public void DumpDiagnostics()
        {
            if (_webview == nint.Zero) return;
            const string script = @"(function(){
  function pick(el){
    if(!el) return null;
    var cs = getComputedStyle(el);
    var r = el.getBoundingClientRect();
    return {
      tag: el.tagName, id: el.id || '', cls: (el.className && typeof el.className === 'string' ? el.className.slice(0,60) : ''),
      rect: [Math.round(r.x), Math.round(r.y), Math.round(r.width), Math.round(r.height)],
      disp: cs.display, vis: cs.visibility, op: cs.opacity,
      color: cs.color, bg: cs.backgroundColor, bgImg: (cs.backgroundImage || '').slice(0,80),
      ml: cs.marginLeft, pl: cs.paddingLeft, ov: cs.overflow, tf: cs.transform,
      gtc: cs.gridTemplateColumns, gcs: cs.gridColumnStart, gce: cs.gridColumnEnd,
      w: cs.width, mw: cs.maxWidth, zi: cs.zIndex, cp: cs.clipPath
    };
  }
  var imgs = Array.from(document.images);
  var brokenImgs = imgs.filter(function(i){ return !i.complete || i.naturalWidth === 0; }).slice(0,5).map(function(i){ return i.currentSrc || i.src; });
  var h1s = Array.from(document.querySelectorAll('h1, [data-testid=""hero""], main > div:first-child, #center_col, #rcnt, #main')).slice(0,8).map(pick);
  var h1Ancestors = [];
  var firstH1 = document.querySelector('h1');
  for (var p = firstH1 ? firstH1.parentElement : null; p && p !== document.body && h1Ancestors.length < 6; p = p.parentElement) {
    h1Ancestors.push(pick(p));
  }
  var canvases = Array.from(document.querySelectorAll('canvas')).slice(0,5).map(pick);
  var videos = Array.from(document.querySelectorAll('video')).slice(0,5).map(function(v){ return { rect: pick(v).rect, ready: v.readyState, src: (v.currentSrc||'').slice(0,80) }; });
  return JSON.stringify({
    url: location.href,
    vp: [innerWidth, innerHeight, devicePixelRatio],
    body: pick(document.body),
    targets: h1s,
    h1Ancestors: h1Ancestors,
    imgTotal: imgs.length,
    brokenImgCount: imgs.filter(function(i){ return !i.complete || i.naturalWidth === 0; }).length,
    brokenImgs: brokenImgs,
    canvases: canvases,
    videos: videos
  });
})()";
            ServoCapi.servo_webview_evaluate_javascript(
                _webview,
                script,
                (nint)(delegate* unmanaged[Cdecl]<byte*, byte*, nint, void>)&OnDiagEvalResult,
                nint.Zero);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
        private static void OnDiagEvalResult(byte* resultJsonPtr, byte* errorPtr, nint userData)
        {
            string res = PtrToUtf8(resultJsonPtr);
            string err = PtrToUtf8(errorPtr);
            Services.CrashTelemetryService.Log(!string.IsNullOrEmpty(err) ? $"[DIAG_ERR] {err}" : $"[DIAG] {res}");
        }

        private nint HandleWndProc(nint hwnd, uint msg, nint wParam, nint lParam)
        {
            switch (msg)
            {
                case WM_ERASEBKGND:
                    return 1;

                case WM_MOUSEACTIVATE:
                    // Never steal activation from MainWindow so Windows DWM Mica Alt stays active.
                    return (nint)MA_NOACTIVATE;

                case WM_PAINT:
                {
                    BeginPaint(hwnd, out var ps);
                    if (_webview != nint.Zero && _visible)
                    {
                        // GEMINI.md invariant #1: paint must be immediately followed by present.
                        int paintRc = ServoCapi.servo_webview_paint(_webview);
                        int presentRc = ServoCapi.servo_webview_present(_webview);
                        if (!_loggedFirstPaint)
                        {
                            _loggedFirstPaint = true;
                            Services.CrashTelemetryService.Log($"First WM_PAINT size={_width}x{_height} paint={paintRc} present={presentRc}");
                        }
                    }
                    EndPaint(hwnd, ref ps);
                    return 0;
                }

                case WM_SETFOCUS:
                    if (_webview != nint.Zero) ServoCapi.servo_webview_set_focused(_webview, true);
                    return 0;

                case WM_KILLFOCUS:
                    if (_webview != nint.Zero) ServoCapi.servo_webview_set_focused(_webview, false);
                    return 0;

                case WM_MOUSEMOVE:
                    if (_webview != nint.Zero)
                    {
                        if (!_trackingMouseLeave)
                        {
                            var tme = new TRACKMOUSEEVENT { cbSize = (uint)Marshal.SizeOf<TRACKMOUSEEVENT>(), dwFlags = 0x00000002, hwndTrack = hwnd };
                            TrackMouseEvent(ref tme);
                            _trackingMouseLeave = true;
                        }
                        GetXY(lParam, out double x, out double y);
                        ServoCapi.servo_webview_notify_mouse_move_event(_webview, x, y, 0);
                    }
                    return 0;

                case WM_MOUSELEAVE:
                    _trackingMouseLeave = false;
                    if (_webview != nint.Zero)
                    {
                        ServoCapi.servo_webview_notify_mouse_leave_event(_webview, false);
                    }
                    return 0;

                case WM_LBUTTONDOWN:
                case WM_LBUTTONUP:
                case WM_RBUTTONDOWN:
                case WM_RBUTTONUP:
                case WM_MBUTTONDOWN:
                case WM_MBUTTONUP:
                    if (_webview != nint.Zero)
                    {
                        if (msg is WM_LBUTTONDOWN or WM_RBUTTONDOWN or WM_MBUTTONDOWN)
                        {
                            ServoCapi.servo_webview_set_focused(_webview, true);
                            ViewportClicked?.Invoke();
                        }
                        int evt = msg is WM_LBUTTONDOWN or WM_RBUTTONDOWN or WM_MBUTTONDOWN
                            ? ServoCapi.SERVO_MOUSE_BUTTON_EVENT_DOWN
                            : ServoCapi.SERVO_MOUSE_BUTTON_EVENT_UP;
                        int btn = msg is WM_LBUTTONDOWN or WM_LBUTTONUP ? ServoCapi.SERVO_MOUSE_BUTTON_LEFT
                            : msg is WM_RBUTTONDOWN or WM_RBUTTONUP ? ServoCapi.SERVO_MOUSE_BUTTON_RIGHT
                            : ServoCapi.SERVO_MOUSE_BUTTON_MIDDLE;
                        GetXY(lParam, out double x, out double y);
                        ServoCapi.servo_webview_notify_mouse_button_event(_webview, evt, btn, x, y, 0);
                    }
                    return 0;

                case WM_MOUSEWHEEL:
                case WM_MOUSEHWHEEL:
                    if (_webview != nint.Zero)
                    {
                        short delta = (short)((wParam.ToInt64() >> 16) & 0xFFFF);
                        if (msg == WM_MOUSEWHEEL && (GetKeyState(0x11) < 0))
                        {
                            ZoomDeltaRequested?.Invoke(delta > 0 ? 0.1f : -0.1f);
                            return 0;
                        }
                        double scaled = (delta / 120.0) * 40.0;
                        double dx = msg == WM_MOUSEHWHEEL ? -scaled : 0.0;
                        double dy = msg == WM_MOUSEWHEEL ? scaled : 0.0;
                        GetXY(lParam, out double x, out double y);
                        ServoCapi.servo_webview_notify_wheel_event(_webview, dx, dy, 0, ServoCapi.SERVO_WHEEL_DELTA_PIXEL, x, y);
                    }
                    return 0;

                case WM_KEYDOWN:
                case WM_KEYUP:
                    if (msg == WM_KEYDOWN && (wParam.ToInt64() & 0xFF) == 'D' &&
                        (GetKeyState(0x11) < 0) && (GetKeyState(0x10) < 0)) // Ctrl+Shift+D
                    {
                        DumpDiagnostics();
                        return 0;
                    }
                    if (_webview != nint.Zero)
                    {
                        int vk = (int)(wParam.ToInt64() & 0xFF);
                        string keyName = VkToWebKey(vk);
                        if (!string.IsNullOrEmpty(keyName))
                        {
                            int evt = msg == WM_KEYDOWN ? ServoCapi.SERVO_KEY_EVENT_DOWN : ServoCapi.SERVO_KEY_EVENT_UP;
                            bool repeat = msg == WM_KEYDOWN && ((lParam.ToInt64() & 0x40000000) != 0);
                            ServoCapi.servo_webview_notify_key_event(_webview, evt, keyName, keyName, 0, 0, repeat, false);
                        }
                    }
                    return 0;

                case WM_CHAR:
                    if (_webview != nint.Zero)
                    {
                        char ch = (char)(wParam.ToInt64() & 0xFFFF);
                        if (!char.IsControl(ch))
                        {
                            string s = ch.ToString();
                            ServoCapi.servo_webview_notify_key_event(_webview, ServoCapi.SERVO_KEY_EVENT_DOWN, s, s, 0, 0, false, false);
                        }
                    }
                    return 0;

                case WM_DESTROY:
                    s_hosts.Remove(hwnd);
                    return 0;
            }

            return DefWindowProcW(hwnd, msg, wParam, lParam);
        }

        private static void GetXY(nint lParam, out double x, out double y)
        {
            long lp = lParam.ToInt64();
            x = (short)(lp & 0xFFFF);
            y = (short)((lp >> 16) & 0xFFFF);
        }

        private static string VkToWebKey(int vk) => vk switch
        {
            0x08 => "Backspace",
            0x09 => "Tab",
            0x0D => "Enter",
            0x1B => "Escape",
            0x20 => " ",
            0x21 => "PageUp",
            0x22 => "PageDown",
            0x23 => "End",
            0x24 => "Home",
            0x25 => "ArrowLeft",
            0x26 => "ArrowUp",
            0x27 => "ArrowRight",
            0x28 => "ArrowDown",
            0x2E => "Delete",
            _ => string.Empty,
        };

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
        private static void OnLoadStatusChanged(nint webview, int status, nint userData)
        {
            if (TryGetHost(userData, out var host))
            {
                Services.CrashTelemetryService.Log($"OnLoadStatusChanged status={status}");
                // Query navigation state synchronously: `webview` is a temporary
                // callback pointer and must not be retained past callback return.
                bool canGoBack = webview != nint.Zero && ServoCapi.servo_webview_can_go_back(webview);
                bool canGoForward = webview != nint.Zero && ServoCapi.servo_webview_can_go_forward(webview);
                host._dispatcher.TryEnqueue(() =>
                {
                    if (host._disposed) return;
                    host._session.IsLoading = status != ServoCapi.SERVO_LOAD_STATUS_COMPLETE;
                    host._session.CanGoBack = canGoBack;
                    host._session.CanGoForward = canGoForward;
                    host.LoadStatusChanged?.Invoke(host._session, status);
                });
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
        private static void OnUrlChanged(nint webview, byte* urlPtr, nint userData)
        {
            string url = PtrToUtf8(urlPtr);
            if (TryGetHost(userData, out var host))
            {
                host._dispatcher.TryEnqueue(() =>
                {
                    host._session.Url = url;
                    host.UrlChanged?.Invoke(host._session, url);
                });
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
        private static void OnTitleChanged(nint webview, byte* titlePtr, nint userData)
        {
            string title = PtrToUtf8(titlePtr);
            if (TryGetHost(userData, out var host))
            {
                host._dispatcher.TryEnqueue(() =>
                {
                    host._session.Title = title;
                    host.TitleChanged?.Invoke(host._session, title);
                });
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
        private static void OnNewFrameReady(nint webview, nint userData)
        {
            if (TryGetHost(userData, out var host) && host._hwnd != nint.Zero && host._visible)
            {
                InvalidateRect(host._hwnd, nint.Zero, false);
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
        private static void OnAnimatingChanged(nint webview, byte animating, nint userData)
        {
            if (TryGetHost(userData, out var host))
            {
                bool isAnimating = animating != 0;
                host._dispatcher.TryEnqueue(() => host.AnimatingChanged?.Invoke(host._session, isAnimating));
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
        private static void OnLoadError(nint webview, int errorCode, byte* errorTextPtr, nint userData)
        {
            string errorText = PtrToUtf8(errorTextPtr);
            Services.CrashTelemetryService.Log($"[LOAD_ERROR] code={errorCode} msg={errorText}");
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
        private static void OnStatusTextChanged(nint webview, byte* textPtr, nint userData)
        {
            string text = PtrToUtf8(textPtr);
            if (TryGetHost(userData, out var host))
            {
                host._dispatcher.TryEnqueue(() =>
                {
                    if (!host._disposed) host.StatusTextChanged?.Invoke(host._session, text);
                });
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
        private static void OnConsoleMessage(nint webview, int level, byte* messagePtr, nint userData)
        {
            if (level >= 3) // Warn / Error
            {
                string msg = PtrToUtf8(messagePtr);
                Services.CrashTelemetryService.Log($"[JS:{level}] {msg}");
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
        private static void OnWebViewCrashed(nint webview, byte* reasonPtr, byte* backtracePtr, nint userData)
        {
            string reason = PtrToUtf8(reasonPtr);
            string backtrace = PtrToUtf8(backtracePtr);
            Services.CrashTelemetryService.Log($"[WEBVIEW_CRASH] {reason}");
            Services.CrashTelemetryService.RecordCrash("WebViewPipelineCrash", $"{reason}\n{backtrace}");
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
        private static void OnRequestPermission(nint webview, byte* originPtr, int permissionType, nint callbackPtr, nint responderPtr)
        {
            if (callbackPtr == nint.Zero) return;
            var cb = (delegate* unmanaged[Cdecl]<byte, nint, void>)callbackPtr;

            // Auto-grant low-risk device enumeration / audio output / wake-lock / gamepad permissions.
            if (permissionType is 6 or 7 or 11 or 12)
            {
                cb(1, responderPtr);
                return;
            }

            string origin = PtrToUtf8(originPtr);
            ServoViewportHost? target = null;
            foreach (var h in s_hosts.Values)
            {
                if (!h._disposed && h.PermissionRequested != null)
                {
                    target = h;
                    if (h._webview == webview) break;
                }
            }
            Services.CrashTelemetryService.Log($"[PERM] type={permissionType} origin={origin} hasTarget={target != null}");

            if (target == null || target._disposed || target.PermissionRequested == null)
            {
                cb(0, responderPtr);
                return;
            }

            bool enqueued = target._dispatcher.TryEnqueue(() =>
            {
                if (target._disposed || target.PermissionRequested == null)
                {
                    cb(0, responderPtr);
                    return;
                }
                target.PermissionRequested.Invoke(origin, permissionType, granted => cb(granted ? (byte)1 : (byte)0, responderPtr));
            });

            if (!enqueued)
            {
                cb(0, responderPtr);
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
        private static byte OnRequestCreateNew(nint parentWebview, nint request, nint userData)
        {
            if (request == nint.Zero) return 0;
            if (TryGetHost(userData, out var host))
            {
                if (host._dispatcher.TryEnqueue(() =>
                {
                    if (!host._disposed)
                    {
                        host.NewTabRequested?.Invoke(request);
                    }
                    else
                    {
                        ServoCapi.servo_create_new_webview_request_free(request);
                    }
                }))
                {
                    return 1;
                }
            }
            return 0;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
        private static void OnFindResult(nint webview, int identifier, int count, nint result, nint userData)
        {
            if (TryGetHost(userData, out var host))
            {
                host._dispatcher.TryEnqueue(() => host.FindResultReceived?.Invoke(host._session, identifier, count));
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
        private static void OnShowAlertDialog(nint webview, byte* messagePtr, nint callback, nint userData)
        {
            string message = PtrToUtf8(messagePtr);
            if (TryGetHost(userData, out var host))
            {
                host._dispatcher.TryEnqueue(() => host.AlertRequested?.Invoke(host._session, message));
            }
        }

        private static bool TryGetHost(nint userData, out ServoViewportHost host)
        {
            if (userData != nint.Zero && GCHandle.FromIntPtr(userData).Target is ServoViewportHost h && !h._disposed)
            {
                host = h;
                return true;
            }
            host = null!;
            return false;
        }

        private static string PtrToUtf8(byte* ptr)
        {
            if (ptr == null) return string.Empty;
            int len = 0;
            while (ptr[len] != 0) len++;
            return Encoding.UTF8.GetString(ptr, len);
        }

        private static void EnsureWindowClassRegistered()
        {
            if (s_classRegistered) return;
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                style = 0x0003,
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(s_wndProc),
                hInstance = GetModuleHandleW(null),
                lpszClassName = WindowClassName,
            };
            RegisterClassExW(ref wc);
            s_classRegistered = true;
        }

        private static nint StaticWndProc(nint hwnd, uint msg, nint wParam, nint lParam)
        {
            if (s_hosts.TryGetValue(hwnd, out var host))
            {
                return host.HandleWndProc(hwnd, msg, wParam, lParam);
            }
            return DefWindowProcW(hwnd, msg, wParam, lParam);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_webview != nint.Zero)
            {
                ServoCapi.servo_webview_free(_webview);
                _webview = nint.Zero;
            }
            if (_hwnd != nint.Zero)
            {
                s_hosts.Remove(_hwnd);
                DestroyWindow(_hwnd);
                _hwnd = nint.Zero;
            }
            if (_selfHandle.IsAllocated)
            {
                _selfHandle.Free();
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WNDCLASSEXW
        {
            public uint cbSize;
            public uint style;
            public nint lpfnWndProc;
            public int cbClsExtra;
            public int cbWndExtra;
            public nint hInstance;
            public nint hIcon;
            public nint hCursor;
            public nint hbrBackground;
            public string? lpszMenuName;
            public string lpszClassName;
            public nint hIconSm;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PAINTSTRUCT
        {
            public nint hdc;
            public int fErase;
            public int left, top, right, bottom;
            public int fRestore;
            public int fIncUpdate;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public byte[] rgbReserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TRACKMOUSEEVENT
        {
            public uint cbSize;
            public uint dwFlags;
            public nint hwndTrack;
            public uint dwHoverTime;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern nint GetModuleHandleW(string? lpModuleName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern ushort RegisterClassExW(ref WNDCLASSEXW lpwcx);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern nint CreateWindowExW(
            uint dwExStyle, string lpClassName, string lpWindowName, uint dwStyle,
            int x, int y, int nWidth, int nHeight, nint hWndParent, nint hMenu, nint hInstance, nint lpParam);

        [DllImport("user32.dll")]
        private static extern nint DefWindowProcW(nint hWnd, uint msg, nint wParam, nint lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyWindow(nint hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool InvalidateRect(nint hWnd, nint lpRect, [MarshalAs(UnmanagedType.Bool)] bool bErase);

        [DllImport("user32.dll")]
        private static extern nint BeginPaint(nint hWnd, out PAINTSTRUCT lpPaint);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EndPaint(nint hWnd, ref PAINTSTRUCT lpPaint);

        [DllImport("user32.dll")]
        private static extern nint SetFocus(nint hWnd);

        [DllImport("user32.dll")]
        private static extern short GetKeyState(int nVirtKey);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT lpEventTrack);
    }
}
