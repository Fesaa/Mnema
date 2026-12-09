# Docker

Mnema is available as a container image, `ghcr.io/fesaa/mnema`, exposing a web interface on **port 8080**. Everything that can be configured is described in [](Configuration.md).

## Docker compose example

> If you mount `/persistent`, `/media`, and `/downloads`. Mnema will start up and not lose data witout needing to configure anything else 

<code-block lang="yaml" language="yaml">
services:
  mnema:
    image: ghcr.io/fesaa/mnema:latest
    container_name: mnema
    ports:
      - "8080:8080"
    environment:
      - TZ=Europe/Brussels
      # - AutoMapperLicense=your_license_here
    volumes:
      - ./data/mnema:/persistent
      - /path/to/your/media:/media
        #If you are planning to use qBit this must point to its download location
      - /path/to/your/downloads:/downloads
      - ./appsettings.json:/Mnema/config/appsettings.json # Optional
    restart: unless-stopped
</code-block>
