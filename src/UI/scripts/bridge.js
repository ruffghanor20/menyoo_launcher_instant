/* Versioned JSON Bridge C# <-> WebView2 JS
   Protocol v1: { v:1, id, type, payload } -> { v:1, id, ok, type, payload, error } */
(function (global) {
  'use strict';

  var seq = 0;
  var pending = Object.create(null);
  var listeners = Object.create(null);
  var isNative = !!(global.chrome && global.chrome.webview);

  function nextId() {
    seq += 1;
    return 'req-' + Date.now() + '-' + seq;
  }

  function emit(eventName, payload) {
    var list = listeners[eventName];
    if (!list) return;
    for (var i = 0; i < list.length; i++) {
      try { list[i](payload); } catch (e) { /* keep bus resilient */ }
    }
  }

  if (isNative) {
    global.chrome.webview.addEventListener('message', function (ev) {
      var msg = ev.data;
      if (typeof msg === 'string') {
        try { msg = JSON.parse(msg); } catch (e) { return; }
      }
      if (!msg || typeof msg !== 'object') return;

      if (msg.id && pending[msg.id]) {
        var entry = pending[msg.id];
        delete pending[msg.id];
        clearTimeout(entry.timer);
        if (msg.ok) {
          entry.resolve(msg.payload);
        } else {
          var err = new Error((msg.error && msg.error.message) || 'Operação rejeitada pelo host.');
          err.code = (msg.error && msg.error.code) || 'BRIDGE_ERROR';
          entry.reject(err);
        }
        return;
      }

      if (msg.event) {
        emit(msg.event, msg.payload);
      }
    });
  }

  function call(type, payload, timeoutMs) {
    if (!isNative) {
      return Promise.reject(new Error('Host nativo WebView2 indisponível fora do aplicativo.'));
    }
    return new Promise(function (resolve, reject) {
      var id = nextId();
      var ms = typeof timeoutMs === 'number' ? timeoutMs : 15000;
      var timer = setTimeout(function () {
        if (pending[id]) {
          delete pending[id];
          var err = new Error('Tempo limite excedido (' + ms + ' ms) em ' + type);
          err.code = 'TIMEOUT';
          reject(err);
        }
      }, ms);

      pending[id] = { resolve: resolve, reject: reject, timer: timer };
      try {
        global.chrome.webview.postMessage(JSON.stringify({
          v: 1,
          id: id,
          type: type,
          payload: payload || {}
        }));
      } catch (e) {
        delete pending[id];
        clearTimeout(timer);
        reject(e);
      }
    });
  }

  function on(eventName, fn) {
    if (!listeners[eventName]) listeners[eventName] = [];
    listeners[eventName].push(fn);
  }

  global.ViceBridge = {
    isNative: isNative,
    call: call,
    on: on
  };
})(window);
