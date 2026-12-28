use std::fs;
use std::io::{Read, Write};
use std::net::{SocketAddr, TcpStream};
use std::path::PathBuf;
use std::time::Duration;

use serde::Deserialize;
use serde_json::{json, Value};

const PLUGIN_ID: &str = "wipeit";
const PLUGIN_NAME: &str = "WIPEit";
const PLUGIN_ACCENT: &str = "#E5484D";
const RPC_TIMEOUT: Duration = Duration::from_millis(250);

#[derive(Debug, Clone, Deserialize)]
pub struct RpcConfig {
    pub port: u16,
    pub token: String,
    #[serde(default)]
    pub pid: u32,
}

#[derive(Debug, Clone)]
pub struct IsleItClient {
    override_config: Option<RpcConfig>,
}

impl Default for IsleItClient {
    fn default() -> Self {
        Self::new()
    }
}

impl IsleItClient {
    pub fn new() -> Self {
        Self {
            override_config: None,
        }
    }

    pub fn with_config(config: RpcConfig) -> Self {
        Self {
            override_config: Some(config),
        }
    }

    fn isleit_data_dir() -> Option<PathBuf> {
        #[cfg(windows)]
        {
            std::env::var_os("LOCALAPPDATA").map(|p| PathBuf::from(p).join("ISLEit"))
        }
        #[cfg(not(windows))]
        {
            directories::BaseDirs::new().map(|d| d.data_local_dir().join("ISLEit"))
        }
    }

    fn load_rpc_config(&self) -> Option<RpcConfig> {
        if let Some(cfg) = &self.override_config {
            return Some(cfg.clone());
        }
        let path = Self::isleit_data_dir()?.join("rpc.json");
        let raw = fs::read_to_string(path).ok()?;
        serde_json::from_str(&raw).ok()
    }

    /// Writes the drop-in plugin manifest under `%LOCALAPPDATA%\ISLEit\plugins\wipeit.json`
    /// and registers via JSON-RPC when ISLEit is running.
    pub fn register_plugin(&self) -> bool {
        let exe_cmd = std::env::current_exe()
            .map(|p| p.to_string_lossy().to_string())
            .unwrap_or_else(|_| "wipeit.exe".to_string());

        if self.override_config.is_none() {
            if let Some(dir) = Self::isleit_data_dir() {
                let plugins_dir = dir.join("plugins");
                if fs::create_dir_all(&plugins_dir).is_ok() {
                    let manifest = json!({
                        "id": PLUGIN_ID,
                        "name": PLUGIN_NAME,
                        "command": exe_cmd,
                        "accent": PLUGIN_ACCENT,
                        "enabled": true
                    });
                    if let Ok(text) = serde_json::to_string_pretty(&manifest) {
                        let _ = fs::write(plugins_dir.join("wipeit.json"), text);
                    }
                }
            }
        }

        self.send_rpc(
            "isleit.registerPlugin",
            json!({
                "id": PLUGIN_ID,
                "name": PLUGIN_NAME,
                "accent": PLUGIN_ACCENT,
                "command": exe_cmd,
                "source": "rpc",
                "enabled": true
            }),
        )
    }

    pub fn push_progress(&self, done: usize, total: usize, current_file: &str) -> bool {
        let ratio = if total == 0 {
            0.0
        } else {
            (done as f64 / total as f64).clamp(0.0, 1.0)
        };
        let exe_cmd = std::env::current_exe()
            .map(|p| p.to_string_lossy().to_string())
            .unwrap_or_default();

        let pid = std::process::id();
        let w = self.send_rpc(
            "isleit.pushWidget",
            json!({
                "id": PLUGIN_ID,
                "title": PLUGIN_NAME,
                "value": format!("{done}/{total}"),
                "sub": current_file,
                "progress": ratio,
                "accent": PLUGIN_ACCENT,
                "pulse": true,
                "command": exe_cmd,
                "pid": pid,
                "ttl_secs": 300
            }),
        );
        let a = self.send_rpc(
            "isleit.activityUpdate",
            json!({
                "id": PLUGIN_ID,
                "label": format!("WIPEit · {done}/{total}"),
                "progress": ratio,
                "pid": pid,
                "ttl_secs": 300
            }),
        );
        w || a
    }

    pub fn send_complete_toast(&self, files_wiped: usize, tags_removed: usize) -> bool {
        let value = format!(
            "{files_wiped} {} · {tags_removed} {} removed",
            if files_wiped == 1 { "file" } else { "files" },
            if tags_removed == 1 { "tag" } else { "tags" }
        );
        self.send_rpc(
            "isleit.toast",
            json!({
                "title": "WIPEit Complete",
                "value": value,
                "accent": "#22C55E",
                "duration_ms": 3200
            }),
        )
    }

    pub fn clear_widget(&self) -> bool {
        let w = self.send_rpc("isleit.removeWidget", json!({ "id": PLUGIN_ID }));
        let a = self.send_rpc("isleit.activityClear", json!({ "id": PLUGIN_ID }));
        w || a
    }

    pub fn send_rpc(&self, method: &str, mut params: Value) -> bool {
        let Some(cfg) = self.load_rpc_config() else {
            return false;
        };

        if let Some(obj) = params.as_object_mut() {
            obj.insert("token".to_string(), Value::String(cfg.token));
        }

        let body = json!({
            "jsonrpc": "2.0",
            "id": 1,
            "method": method,
            "params": params
        })
        .to_string();

        let addr = SocketAddr::from(([127, 0, 0, 1], cfg.port));
        let Ok(mut stream) = TcpStream::connect_timeout(&addr, RPC_TIMEOUT) else {
            return false;
        };
        let _ = stream.set_read_timeout(Some(RPC_TIMEOUT));
        let _ = stream.set_write_timeout(Some(RPC_TIMEOUT));

        let req = format!(
            "POST / HTTP/1.1\r\nHost: 127.0.0.1:{}\r\nContent-Type: application/json\r\nContent-Length: {}\r\nConnection: close\r\n\r\n{}",
            cfg.port,
            body.len(),
            body
        );
        if stream.write_all(req.as_bytes()).is_err() {
            return false;
        }
        let mut resp = [0u8; 512];
        let _ = stream.read(&mut resp);
        true
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::net::TcpListener;
    use std::sync::{Arc, Mutex};
    use std::thread;

    #[test]
    fn sends_register_progress_toast_and_clear_over_tcp() {
        let listener = TcpListener::bind("127.0.0.1:0").unwrap();
        let port = listener.local_addr().unwrap().port();
        let received = Arc::new(Mutex::new(Vec::<Value>::new()));
        let recv_clone = Arc::clone(&received);

        let server = thread::spawn(move || {
            for _ in 0..6 {
                let Ok((mut stream, _)) = listener.accept() else {
                    break;
                };
                let mut buf = [0u8; 4096];
                let n = stream.read(&mut buf).unwrap_or(0);
                let text = String::from_utf8_lossy(&buf[..n]);
                if let Some((_, body)) = text.split_once("\r\n\r\n") {
                    if let Ok(val) = serde_json::from_str::<Value>(body) {
                        recv_clone.lock().unwrap().push(val);
                    }
                }
                let _ = stream.write_all(
                    b"HTTP/1.1 200 OK\r\nContent-Length: 27\r\n\r\n{\"jsonrpc\":\"2.0\",\"result\":{}}",
                );
            }
        });

        let client = IsleItClient::with_config(RpcConfig {
            port,
            token: "test-secret".into(),
            pid: 9999,
        });

        assert!(client.register_plugin());
        assert!(client.push_progress(3, 10, "photo.jpg"));
        assert!(client.send_complete_toast(10, 42));
        assert!(client.clear_widget());

        server.join().unwrap();

        let calls = received.lock().unwrap();
        let methods: Vec<&str> = calls
            .iter()
            .filter_map(|v| v.get("method").and_then(Value::as_str))
            .collect();
        assert_eq!(
            methods,
            vec![
                "isleit.registerPlugin",
                "isleit.pushWidget",
                "isleit.activityUpdate",
                "isleit.toast",
                "isleit.removeWidget",
                "isleit.activityClear",
            ]
        );
        assert_eq!(calls[0]["params"]["token"], "test-secret");
        assert_eq!(calls[0]["params"]["id"], "wipeit");
        assert_eq!(calls[1]["params"]["pid"], std::process::id());
        assert_eq!(calls[1]["params"]["ttl_secs"], 300);
        assert_eq!(calls[2]["params"]["pid"], std::process::id());
        assert_eq!(calls[2]["params"]["ttl_secs"], 300);
        assert_eq!(calls[3]["params"]["value"], "10 files · 42 tags removed");
    }
}
