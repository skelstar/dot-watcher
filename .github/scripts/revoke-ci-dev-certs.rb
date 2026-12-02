# Revokes the "Created via API" Development certificates that earlier TestFlight runs left behind.
#
# Each run's archive signs for development, and the runner's keychain starts empty, so xcodebuild makes a
# new Development certificate through the App Store Connect API key every time. Apple caps how many an
# account can have, and once it's full the archive fails with "reached the maximum number of certificates".
# Those certificates are useless after their run: the private key went with the runner.
#
# Only Development certificates whose name says "Created via API" are revoked. Personal ones made by Xcode
# ("Apple Development: <your name>") and every Distribution certificate, including the cloud-managed one
# the export signs with, are left alone.
#
# Standard library only (the runner's Ruby may be old): signs the API token by hand.
#
# Env: ASC_KEY_ID, ASC_ISSUER_ID, ASC_KEY_PATH (the AuthKey .p8 file).

require "openssl"
require "json"
require "net/http"
require "base64"

API_HOST = "api.appstoreconnect.apple.com"
MATCH = /Created via API/i

def b64url(data)
  Base64.urlsafe_encode64(data, padding: false)
end

def token
  key = OpenSSL::PKey::EC.new(File.read(ENV.fetch("ASC_KEY_PATH")))
  now = Time.now.to_i
  header = { alg: "ES256", kid: ENV.fetch("ASC_KEY_ID"), typ: "JWT" }
  payload = { iss: ENV.fetch("ASC_ISSUER_ID"), iat: now, exp: now + 600, aud: "appstoreconnect-v1" }
  signing_input = "#{b64url(header.to_json)}.#{b64url(payload.to_json)}"
  # OpenSSL gives a DER signature; a JWT wants the raw 32-byte r and s joined.
  der = key.sign(OpenSSL::Digest::SHA256.new, signing_input)
  r, s = OpenSSL::ASN1.decode(der).value.map { |n| n.value.to_s(2).rjust(32, "\x00".b) }
  "#{signing_input}.#{b64url(r + s)}"
end

def request(http, req, jwt)
  req["Authorization"] = "Bearer #{jwt}"
  http.request(req)
end

jwt = token
Net::HTTP.start(API_HOST, 443, use_ssl: true) do |http|
  path = "/v1/certificates?limit=200&filter%5BcertificateType%5D=DEVELOPMENT,IOS_DEVELOPMENT"
  res = request(http, Net::HTTP::Get.new(path), jwt)
  abort "Listing certificates failed: HTTP #{res.code} #{res.body}" unless res.code == "200"

  certs = JSON.parse(res.body).fetch("data")
  puts "#{certs.size} Development certificate(s) on the account:"
  revoked = 0
  certs.each do |cert|
    a = cert["attributes"] || {}
    label = "#{a['name']} / #{a['displayName']} (#{a['certificateType']}, expires #{a['expirationDate']})"
    unless "#{a['name']} #{a['displayName']}" =~ MATCH
      puts "  keep    #{label}"
      next
    end
    del = request(http, Net::HTTP::Delete.new("/v1/certificates/#{cert['id']}"), jwt)
    if del.code == "204"
      revoked += 1
      puts "  revoked #{label}"
    else
      puts "::warning::Couldn't revoke #{label}: HTTP #{del.code} #{del.body}"
    end
  end
  puts "Revoked #{revoked}."
end
