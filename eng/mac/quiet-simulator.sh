#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Stops the services of iOS that no page of the app needs, in a simulated iPhone that is up:
#
#   xcrun simctl spawn <identifier> launchctl list > <list>
#   eng/mac/quiet-simulator.sh <list> <stopped>
#
# A new simulated iPhone starts some 260 services at once, which take all of GitHub's Mac, with its three cores
# and 7 GB: its load goes to between 330 and 430, and a call of simctl can then hang for minutes.
#
# The processes of a simulated iPhone are processes of the Mac, and the list says which one belongs to which
# service. This script stops those of the needless services where they are (SIGSTOP), and adds their numbers to
# the file <stopped>. iOS starts no service again that is stopped, as it would one that ended. A service that
# starts later is stopped by a second call, so the callers call it after the boot and after the install. They end
# the stopped processes before they shut the simulated iPhone down, because a stopped one does not end by itself.
#
# What goes on: everything that shows, installs or runs an app, types, plays a sound, reads a controller, notifies
# or holds a key. If a page ever waits for one of the services below, take its name out here.
#
# It asks the simulator nothing, so it cannot hang on one that stopped answering. Bash 3.2 (C-0010 section 1).

set -euo pipefail

if [ $# -ne 2 ] || [ ! -f "$1" ]; then
    echo "usage: eng/mac/quiet-simulator.sh <what launchctl list says> <file for the numbers>" >&2
    exit 2
fi

# The names without their com.apple, which all of them have, by what they serve.
needless() {
    cat << 'NAMES'
# Siri, Apple Intelligence and what learns from the user.
Archetype.textcontextd
GenerativeFunctions.agentstored
assistant_cdmd
assistant_service
assistantd
biomed
biomesyncd
callintelligenced
corespeechd
fitnessintelligenced
generativeexperiencesd
handwritingd
imageplaygroundd
intelligencecontextd
intelligenceflowd
intelligenceplatformd
intelligencetasksd
knowledgeconstructiond
mlhostd
mlruntimed
modelcatalogd
modelmanagerd
peopled
proactiveeventtrackerd
relatived
siriactionsd
siriinferenced
siriknowledged
sirittsd
speechmaintenanced
spotlightknowledged
spotlightknowledged.updater
suggestd
synapse.contentlinkingd
textcomposerd
textunderstandingd
toolkitd
translationd
triald
voicebankingd
# Search.
corespotlightservice
fileindexerd
hybridsearchd
parsec-fbf
parsecd
searchd
searchtoold
# Photos, music and other media.
assetsd
assetsd.nebulad
avatarsd
bookdatastored
cloudphotod
cloudphotod.sync
mediaanalysisd
mediaanalysisd.service
medialibraryd
mediastream.mstreamd
musicd
photoanalysisd
photos.ImageConversionService
photos.VideoConversionService
photosface
shazamd
shazameventsd
stickersd
tvremoted
videosubscriptionsd
# iCloud, accounts of a company, and copies between devices.
CloudSettingsSyncAgent
RemoteManagementAgent
SecureBackupDaemon
bird
ckdiscretionaryd
ckdiscretionaryd.sync
cksharingmanagementd
cloudd
cloudd.sync
companiond
dataaccess.dataaccessd
devicemanagementclient.mdmd
devicemanagementclient.mdmuserd
devicemanagementclient.teslad
exchangesyncd
icloudmailagent
icloudsubscriptionoptimizerd
itunescloudd
nanobackupd
nanoprefsyncd
nanoregistryd
nanoregistrylaunchd
nanotimekitcompaniond
protectedcloudstorage.protectedcloudkeysyncing
rapportd
remotemanagementd
replicatord
resourcegrabberd.companion
revisiond
security.cloudkeychainproxy3
securityuploadd
storagedatad
syncdefaultsd
syncdefaultsd.sync
wcd
# Shops, games and payment.
amsaccountsd
amsengagementd
amsondevicestoraged
ap.adprivacyd
ap.promotedcontentd
appstorecomponentsd
appstored
businessservicesd
financed
finhealthd
gamed
gamesaved
itunesstored
jetpackassetd
merchantd
passd
webkit.adattributiond
# Health and fitness.
activityawardsd
activitysharingd
fitcore
fitcore.session
fitnesscoachingd
healthappd
healthcontentd
healthd
healtheventsd
healthrecordsd
sensorkitd
sleepd
# Mail, messages, calendar, family and home.
FamilyControlsAgent
ScreenTimeAgent
ScreenTimeSettingsAgent
StatusKitAgent
UsageTrackingAgent
asktod
calaccessd
contacts.postersyncd
email.maild
facetimemessagestored
familycircled
familynotificationd
followupd
homed
homeeventsd
imautomatichistorydeletionagent
imtransferagent
keychainsharingmessagingd
messagesescrowd
progressd
recentsd
remindd
sociallayerd
# Maps, the car, and finding devices.
CarPlayApp
Maps.geocorrectiond
Maps.mapssyncd
Maps.pushdaemon
apsd
apsd.tcpdump.en0
apsd.tcpdump.pdp_ip0
carkitd
findmy.findmylocated
geoanalyticsd
geod
maps.destinationd
navd
routined
safetycheckd
sosd
# The rest: news, weather, reports, documents of identity, downloads of assets.
Safari.passwordbreachd
SafariBookmarksSyncAgent
appleaccounttransparencyd
assetsubscriptiond
coreidvd
diagnosticextensionsd
feedbackd
idcredd
mobileassetd
newsd
rtcreportingd
safarifetcherd
tipsd
weatherd
webkit.webpushd
NAMES
}
names=$(needless)
stopped=0
while read -r pid _ label; do
    case "$pid" in
        '' | *[!0-9]*) continue ;;
    esac
    case $'\n'"$names"$'\n' in
        *$'\n'"${label#com.apple.}"$'\n'*) ;;
        *) continue ;;
    esac
    if kill -STOP "$pid" 2> /dev/null; then
        echo "$pid" >> "$2"
        stopped=$((stopped + 1))
    fi
done < "$1"
echo "quiet-simulator: $stopped services that no page needs are stopped. The load of the Mac: $(
    sysctl -n vm.loadavg 2> /dev/null || true)"
